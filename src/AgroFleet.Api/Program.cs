using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using AgroFleet.Application;
using AgroFleet.Contracts;
using AgroFleet.Domain;
using AgroFleet.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

if (args is ["--hash-password", var accountName])
{
    var password = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(accountName))
    {
        Console.Error.WriteLine("Укажите имя пользователя и передайте пароль по стандартному вводу.");
        Environment.ExitCode = 2;
        return;
    }
    Console.WriteLine(new PasswordHasher<string>().HashPassword(accountName,password));
    return;
}

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
bool devSqlite = cfg.GetValue<bool>("Agro:DevSqlite") && builder.Environment.IsDevelopment();
bool demo = cfg.GetValue<bool>("Agro:Demo");
var key = cfg["Agro:SigningKey"] ?? "";
if (Encoding.UTF8.GetByteCount(key) < 32)
    throw new InvalidOperationException("Agro__SigningKey: необходим случайный ключ из 32 или более байтов.");
var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
var store = devSqlite ? FleetStore.Sqlite(cfg["Agro:SqlitePath"] ?? "agrofleet-dev.db",journalChanges:true) :
    FleetStore.Postgres(cfg.GetConnectionString("Fleet") ?? throw new InvalidOperationException("Задайте ConnectionStrings__Fleet."));
builder.Services.AddSingleton<IFleetStore>(store);
builder.Services.AddOpenApi();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
    options.TokenValidationParameters = new()
    {
        ValidateIssuer = true, ValidIssuer = "AgroFleet",
        ValidateAudience = true, ValidAudience = "AgroFleet.Client",
        ValidateIssuerSigningKey = true, IssuerSigningKey = credentials.Key,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(20),
        RoleClaimType = ClaimTypes.Role
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 3 * 1024 * 1024);

var accounts = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);
var hasher = new PasswordHasher<string>();
foreach (var role in new[] { "Admin", "Engineer", "Mechanic", "Operator" })
{
    var user = cfg[$"Agro:Users:{role}:User"];
    var hash = cfg[$"Agro:Users:{role}:Hash"];
    var password = builder.Environment.IsDevelopment() ? cfg[$"Agro:Users:{role}:Password"] : null;
    if (string.IsNullOrWhiteSpace(user) || (string.IsNullOrWhiteSpace(hash) && string.IsNullOrWhiteSpace(password))) continue;
    if (hash is null) hash = hasher.HashPassword(user, password!);
    var employee = Guid.TryParse(cfg[$"Agro:Users:{role}:EmployeeId"], out var id) ? id : (Guid?)null;
    accounts.Add(user, new(role, hash, employee));
}
var fallbackHash = hasher.HashPassword("unknown", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapOpenApi().RequireAuthorization(policy => policy.RequireRole("Admin", "Engineer"));
await store.Initialize(demo ? FleetDemo.Create(DateOnly.FromDateTime(DateTime.UtcNow)) : null);
app.MapGet("/health", () => Results.Ok(new { service = "AgroFleet" }));
app.MapPost("/auth/token", (SignIn input) =>
{
    if (input.User is null || input.Password is null || input.User.Length > 100 || input.Password.Length > 512)
        return Results.Unauthorized();
    var found = accounts.TryGetValue(input.User, out var account);
    var verified = hasher.VerifyHashedPassword(input.User, account?.PasswordHash ?? fallbackHash, input.Password);
    if (!found || verified == PasswordVerificationResult.Failed) return Results.Unauthorized();
    var expires = DateTimeOffset.UtcNow.AddMinutes(45);
    List<Claim> claims = [new(ClaimTypes.Name, input.User), new(ClaimTypes.Role, account!.Role)];
    if (account.EmployeeId is Guid employee) claims.Add(new("employee", employee.ToString()));
    var token = new JwtSecurityToken("AgroFleet", "AgroFleet.Client", claims, expires: expires.UtcDateTime,
        signingCredentials: credentials);
    return Results.Ok(new Session(new JwtSecurityTokenHandler().WriteToken(token), account.Role, expires));
}).RequireRateLimiting("login");

app.MapGet("/fleet", async (long? after, IFleetStore data, ClaimsPrincipal user, CancellationToken ct) =>
{
    var state = await data.Read(ct);
    if (after == state.Revision) return Results.NoContent();
    return Results.Ok(ViewFor(user, state));
}).RequireAuthorization();

app.MapGet("/fleet/changes", async (long after,ClaimsPrincipal user,CancellationToken ct) =>
{
    var delta=await store.ChangesAfter(after,ct);
    if (delta is null) return Results.Conflict(new {message="Запросите актуальный снимок."});
    if (delta.Through==delta.From) return Results.NoContent();
    if (user.IsInRole("Engineer")) delta.Tables.Remove("audit");
    return Results.Ok(delta);
}).RequireAuthorization(p=>p.RequireRole("Admin","Engineer"));

app.MapPost("/sync", async (Operation command, IFleetStore data, ClaimsPrincipal user, CancellationToken ct) =>
{
    try
    {
        var state = await data.Read(ct);
        if (!Allowed(user, command, state)) return Results.Forbid();
        if (command.Day > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)))
            return Results.BadRequest(new { message = "Дата операции слишком далеко в будущем." });
        return Results.Ok(await data.Apply(command, user.Identity!.Name!, false, ct));
    }
    catch (ConflictException e) { return Results.Conflict(new SyncConflict(e.Revision, e.Message)); }
    catch (Exception e) when (e is RuleViolation or JsonException or OverflowException or ArgumentOutOfRangeException or NullReferenceException)
    {
        return Results.BadRequest(new { message = e is RuleViolation ? e.Message : "Некорректные данные операции." });
    }
}).RequireAuthorization();
app.Run();

static Guid? Employee(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue("employee"), out var id) ? id : null;
static bool Allowed(ClaimsPrincipal user, Operation op, Fleet state)
{
    if (op.Kind == "batch") return FleetOperations.Read<Batch>(op).Items.All(x => x.Kind != "batch" && Allowed(user, x, state));
    if (user.IsInRole("Admin")) return true;
    if (user.IsInRole("Engineer")) return op.Kind is not ("department.save" or "employee.save" or "supplier.save");
    if (Employee(user) is not Guid employee) return false;
    bool Assigned(Guid machine) => state.Machines.Any(x => x.Id == machine && x.EmployeeId == employee);
    bool WorkAssigned(Guid work) => state.Work.Any(x => x.Id == work && x.EmployeeId == employee);
    bool RepairAssigned(Guid repair) => state.Repairs.Any(x=>x.Id==repair && x.EmployeeId==employee);
    bool RepairReported(Guid repair) => state.Repairs.Any(x=>x.Id==repair && (x.ReportedBy ?? x.EmployeeId)==employee);
    bool SaveAssignedRepair(Repair repair) =>
        state.Repairs.Find(x=>x.Id==repair.Id) is Repair old && old.EmployeeId==employee &&
        repair.EmployeeId==old.EmployeeId;
    bool SaveOwnReport(Repair r)
    {
        if (!Assigned(r.MachineId) || r.Status!=RepairStatus.Open || r.Cost!=0) return false;
        var old=state.Repairs.Find(x=>x.Id==r.Id);
        return old is null ? r.ReportedBy==employee && r.EmployeeId is null :
            (old.ReportedBy ?? old.EmployeeId)==employee && (old.EmployeeId is null || old.EmployeeId==employee) &&
                r.ReportedBy==old.ReportedBy && r.EmployeeId==old.EmployeeId;
    }
    if (op.Kind == "attachment.add")
    {
        var file = FleetOperations.Read<Attachment>(op);
        return user.IsInRole("Mechanic") && (file.WorkId is Guid workId && WorkAssigned(workId) ||
            file.RepairId is Guid repairId && RepairAssigned(repairId)) ||
            user.IsInRole("Operator") && Assigned(file.MachineId) && file.RepairId is Guid own && RepairReported(own);
    }
    if (user.IsInRole("Mechanic")) return op.Kind switch
    {
        "work.complete" => WorkAssigned(FleetOperations.Read<Complete>(op).WorkId),
        "work.status" => FleetOperations.Read<StatusChange>(op) is { Status: "InProgress" } change && WorkAssigned(change.Id),
        "repair.save" => SaveAssignedRepair(FleetOperations.Read<Repair>(op)),
        "repair.complete" => SaveAssignedRepair(FleetOperations.Read<RepairComplete>(op).Repair),
        _ => false
    };
    return user.IsInRole("Operator") && (op.Kind switch
    {
        "usage.save" => FleetOperations.Read<Usage>(op) is { } u && u.EmployeeId == employee && Assigned(u.MachineId)
            && !state.Usage.Any(x => x.Id == u.Id && x.EmployeeId != employee),
        "repair.save" => SaveOwnReport(FleetOperations.Read<Repair>(op)),
        _ => false
    });

}

static Fleet ViewFor(ClaimsPrincipal user, Fleet f)
{
    if (user.IsInRole("Admin")) return f;
    if (user.IsInRole("Engineer"))
    {
        f.Audit.Clear();
        return f;
    }
    if (Employee(user) is not Guid employee) return new() { Revision = f.Revision };
    var machineIds = f.Machines.Where(x => x.EmployeeId == employee).Select(x => x.Id).ToHashSet();
    bool mechanic=user.IsInRole("Mechanic");
    if (mechanic)
    {
        machineIds.UnionWith(f.Work.Where(x=>x.EmployeeId==employee).Select(x=>x.MachineId));
        machineIds.UnionWith(f.Repairs.Where(x=>x.EmployeeId==employee).Select(x=>x.MachineId));
    }
    var work = f.Work.Where(x => machineIds.Contains(x.MachineId) &&
        (x.EmployeeId == employee || user.IsInRole("Operator") && x.EmployeeId is null)).ToList();
    var machines = f.Machines.Where(x => machineIds.Contains(x.Id))
        .Select(x => x with { DepartmentId = null, EmployeeId = x.EmployeeId == employee ? employee : null,
            PurchasePrice = 0 }).ToList();
    var repairs = f.Repairs.Where(x=>machineIds.Contains(x.MachineId) &&
            (mechanic ? x.EmployeeId==employee : (x.ReportedBy ?? x.EmployeeId)==employee))
        .Select(x=>x with { Cost=0, EmployeeId=x.EmployeeId==employee ? employee : null,
            ReportedBy=x.ReportedBy==employee ? employee : null }).ToList();
    var workIds = work.Select(x => x.Id).ToHashSet();
    var repairIds = repairs.Select(x => x.Id).ToHashSet();
    var reservations=mechanic ? f.Reservations.Where(x=>workIds.Contains(x.WorkId)).ToList() : [];
    var parts=mechanic ? f.Parts.Select(x => x with
    {
        SupplierId=null, UnitPrice=0,
        Opening=f.Available(x)+reservations.Where(r=>r.PartId==x.Id && !r.Released).Sum(r=>r.Quantity)
    }).ToList() : [];
    return new()
    {
        Revision = f.Revision, Machines = machines, Settings = f.Settings,
        Parts=parts, Reservations=reservations,
        Attachments = f.Attachments.Where(x => machineIds.Contains(x.MachineId) &&
            (x.WorkId is not Guid w || workIds.Contains(w)) && (x.RepairId is not Guid r || repairIds.Contains(r))).ToList(),
        Rules = f.Rules, Work = work.Select(x => x with { Cost = 0 }).ToList(),
        Repairs = repairs,
        Employees = f.Employees.Where(x => x.Id == employee).ToList(), Departments = f.Departments,
        Usage = f.Usage.Where(x => machineIds.Contains(x.MachineId) && x.EmployeeId == employee).ToList()
    };
}

internal sealed record Account(string Role, string PasswordHash, Guid? EmployeeId);
public partial class Program;
