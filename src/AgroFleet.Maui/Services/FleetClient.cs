using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AgroFleet.Application;
using AgroFleet.Contracts;
using AgroFleet.Domain;
using AgroFleet.Infrastructure;

namespace AgroFleet.Maui.Services;

public sealed class FleetClient
{
    private readonly SemaphoreSlim mutex = new(1,1);
    private FleetStore? local;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private string? endpoint;
    private string? token;
    private string? role;
    private string? user;
    public bool OnlineMode => endpoint != null;
    public string? Role => role;
    public string Scope => endpoint is null ? "demo" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{endpoint}|{user}")))[..16];
    public string ConnectionStatus => endpoint is null ? "Учебная база на устройстве." :
        $"Сервер: {endpoint}\nПоследний обмен: {Preferences.Default.Get("agro.last-sync."+Scope,"ещё не выполнен")}";
    public bool CanManage => !OnlineMode || role is "Admin" or "Engineer";
    public DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private async Task<FleetStore> Database()
    {
        if (local != null) return local;
        endpoint = Preferences.Get("agro.endpoint", "");
        user = Preferences.Get("agro.user", "");
        role = Preferences.Get("agro.role", "");
        if (string.IsNullOrEmpty(endpoint)) endpoint = null;
        if (endpoint != null) token = await SecureStorage.GetAsync("agro.session");
        var store = CreateStore(endpoint, user);
        await store.Initialize(endpoint is null ? FleetDemo.Create(Today) : null);
        local = store;
        return store;
    }

    private static FleetStore CreateStore(string? url, string? login)
    {
        var name = url is null ? "demo" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{url}|{login}")))[..16];
        return FleetStore.Sqlite(Path.Combine(FileSystem.AppDataDirectory, $"agro-{name}.db"));
    }

    public async Task<Fleet> Load()
    {
        await mutex.WaitAsync();
        try { return await (await Database()).Read(); }
        finally { mutex.Release(); }
    }

    public async Task Save<T>(string kind, T value)
    {
        await mutex.WaitAsync();
        try
        {
            var db = await Database();
            var state = await db.Read();
            await db.Apply(FleetOperations.New(state, kind, value, Today), user ?? "Локальный пользователь", OnlineMode);
        }
        finally { mutex.Release(); }
    }

    public async Task Connect(string url, string login, string password)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var address) || address.Scheme != "https" ||
            !string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query) || !string.IsNullOrEmpty(address.Fragment))
            throw new RuleViolation("Введите адрес сервера HTTPS без параметров.");
        login = login.Trim();
        string root = address.AbsoluteUri.TrimEnd('/');
        await mutex.WaitAsync();
        try
        {
            using var response = await http.PostAsJsonAsync(root + "/auth/token", new SignIn(login,password));
            if (!response.IsSuccessStatusCode) throw new RuleViolation("Не удалось войти. Проверьте адрес и учётные данные.");
            var session = await response.Content.ReadFromJsonAsync<Session>() ?? throw new RuleViolation("Пустой ответ сервера.");
            var store = CreateStore(root, login);
            await store.Initialize(null);
            if ((await store.Pending()).Count == 0)
                await store.ReplaceWith(await Fetch(root,session.Token) ?? throw new RuleViolation("Сервер не вернул данные."));
            await SecureStorage.SetAsync("agro.session", session.Token);
            Preferences.Set("agro.endpoint", root); Preferences.Set("agro.user", login); Preferences.Set("agro.role", session.Role);
            endpoint = root; token = session.Token; role = session.Role; user = login; local = store;
            Preferences.Default.Set("agro.last-sync."+Scope,DateTimeOffset.Now.ToString("g"));
        }
        finally { mutex.Release(); }
    }

    public async Task<int> Synchronize(bool acceptServer = false)
    {
        await mutex.WaitAsync();
        try
        {
            var store = await Database();
            if (endpoint is null) throw new RuleViolation("Войдите на сервер в разделе «Подключение».");
            if (token is null) throw new RuleViolation("Срок сеанса истёк. Войдите снова.");
            int sent = 0;
            if (!acceptServer)
            {
                foreach (var operation in await store.Pending())
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint + "/sync");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    request.Content = JsonContent.Create(operation);
                    using var response = await http.SendAsync(request);
                    if (response.StatusCode == HttpStatusCode.Conflict)
                        throw new RuleViolation("Есть конфликт версий. Очередь сохранена. Можно принять версию сервера после подтверждения.");
                    if (!response.IsSuccessStatusCode)
                        throw new RuleViolation($"Сервер отклонил операцию (HTTP {(int)response.StatusCode}). Очередь сохранена.");
                    var receipt=await response.Content.ReadFromJsonAsync<Receipt>();
                    if (receipt?.Id!=operation.Id || receipt.Revision!=operation.ExpectedRevision+1)
                        throw new RuleViolation("Ответ сервера не соответствует операции. Очередь сохранена.");
                    await store.Acknowledge(operation.Id);
                    sent++;
                }
            }
            Fleet? state;
            if (!acceptServer && sent==0 && role is "Admin" or "Engineer")
            {
                var localState=await store.Read();
                state=await FetchChanges(endpoint,token,localState);
            }
            else
            {
                state=await Fetch(endpoint,token);
            }
            if (state is not null) await store.ReplaceWith(state, acceptServer);
            Preferences.Default.Set("agro.last-sync."+Scope,DateTimeOffset.Now.ToString("g"));
            return sent;
        }
        finally { mutex.Release(); }
    }

    private async Task<Fleet?> FetchChanges(string url,string jwt,Fleet state)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,$"{url}/fleet/changes?after={state.Revision}");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",jwt);
        using var response=await http.SendAsync(request);
        if (response.StatusCode==HttpStatusCode.NoContent) return null;
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            return await Fetch(url,jwt);
        if (!response.IsSuccessStatusCode) throw new RuleViolation("Сервер не подтвердил сеанс.");
        var delta=await response.Content.ReadFromJsonAsync<FleetDelta>() ?? throw new RuleViolation("Сервер не вернул изменения.");
        return FleetChanges.Apply(state,delta);
    }

    private async Task<Fleet?> Fetch(string url, string jwt, long? after=null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url + "/fleet" + (after is long v ? $"?after={v}" : ""));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var response = await http.SendAsync(request);
        if (response.StatusCode==HttpStatusCode.NoContent && after.HasValue) return null;
        if (!response.IsSuccessStatusCode) throw new RuleViolation("Сервер не подтвердил сеанс.");
        return await response.Content.ReadFromJsonAsync<Fleet>();
    }

    public async Task RestoreDemo(Fleet snapshot)
    {
        await mutex.WaitAsync();
        try
        {
            var db = await Database();
            if (OnlineMode) throw new RuleViolation("Восстановление доступно в учебном режиме.");
            var saved = PortableData.MakeBackup(await db.Read());
            string path = Path.Combine(FileSystem.AppDataDirectory,"agro-before-restore.json");
            await File.WriteAllTextAsync(path,System.Text.Json.JsonSerializer.Serialize(saved));
            await db.ReplaceWith(snapshot);
            Preferences.Set("agro.backup-date",DateTimeOffset.Now.ToString("g"));
        }
        finally { mutex.Release(); }
    }

    public async Task Demo()
    {
        await mutex.WaitAsync();
        try
        {
            Preferences.Remove("agro.endpoint"); Preferences.Remove("agro.user"); Preferences.Remove("agro.role");
            SecureStorage.Remove("agro.session");
            endpoint = token = role = user = null;
            local = null;
        }
        finally { mutex.Release(); }
    }
}
