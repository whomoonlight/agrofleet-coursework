using System.Collections.ObjectModel;
using System.Globalization;
using AgroFleet.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.ViewModels;

public sealed record Choice(Guid Id, string Name);
public sealed partial class Field(string title, string? value = "", List<Choice>? choices = null, bool password = false) : ObservableObject
{
    public string Title { get; } = title;
    public bool IsToggle { get; init; }
    public bool IsText => choices is null && !IsToggle;
    public bool IsChoice => choices is not null;
    public bool IsPassword => password;
    public List<Choice>? Choices => choices;
    [ObservableProperty] private string? text = value;
    [ObservableProperty] private Choice? selected;
    [ObservableProperty] private bool isChecked;
    public Guid Id() => Selected is { Id: var id } && id != Guid.Empty ? id : throw new RuleViolation($"Выберите: {Title}.");
    public Guid? OptionalId() => Selected is { Id: var id } && id != Guid.Empty ? id : null;
    public string Value() => Text?.Trim() ?? "";
    public decimal Decimal() => Parse(Value(), out var number) ? number : throw new RuleViolation($"Введите число: {Title}.");
    public decimal? OptionalDecimal() => Value() == "" ? null : Decimal();
    public int Int() => int.TryParse(Value(), out var number) ? number : throw new RuleViolation($"Введите целое число: {Title}.");
    public int? OptionalInt() => Value() == "" ? null : Int();
    public DateOnly Date() => DateOnly.TryParseExact(Value(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)
        ? date : throw new RuleViolation($"Укажите {Title} в формате ГГГГ-ММ-ДД.");
    public DateOnly? OptionalDate() => Value() == "" ? null : Date();
    public int? OptionalTimeMinute()
    {
        if (Value()=="") return null;
        if (!TimeOnly.TryParseExact(Value(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))
            throw new RuleViolation($"Укажите {Title} в формате ЧЧ:ММ.");
        return time.Hour*60+time.Minute;
    }
    public DateTime Time() => DateTime.TryParseExact(Value(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt)
        ? dt : throw new RuleViolation($"Укажите {Title} в формате ГГГГ-ММ-ДД ЧЧ:ММ.");
    public long Money() => checked((long)Math.Round(Decimal() * 100, MidpointRounding.AwayFromZero));
    private static bool Parse(string s,out decimal value) =>
        decimal.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value);

    public static Field Select(string label, IEnumerable<Choice> choices, Guid? selected = null, bool optional = false)
    {
        var items = choices.ToList();
        if (optional) items.Insert(0,new(Guid.Empty,"Не выбрано"));
        return new(label, choices: items) { Selected = items.Find(x => x.Id == selected) ?? items.FirstOrDefault() };
    }
}

public sealed partial class Form(string title, IReadOnlyList<Field> fields, Func<Task> store, Func<Task> close) : ObservableObject
{
    public string Title => title;
    public IReadOnlyList<Field> Fields => fields;
    [ObservableProperty] private string error = "";
    [RelayCommand]
    private async Task Save()
    {
        try { Error = ""; await store(); await close(); }
        catch (Exception e) { Error = Workspace.Explain(e); }
    }

    [RelayCommand] private Task Cancel() => close();
}

public sealed record Card(string Title, string Detail, string Status, string? ActionTitle, IAsyncRelayCommand? Action)
{
    public bool HasAction => Action != null;
}
