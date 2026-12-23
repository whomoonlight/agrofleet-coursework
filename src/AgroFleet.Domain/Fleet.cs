namespace AgroFleet.Domain;

public enum MachineStatus { Ready, Service, Repair, Archived }
public enum WorkStatus { Scheduled, InProgress, Completed, Cancelled }
public enum Urgency { Normal, Approaching, Due, Overdue }
public enum RepairStatus { Open, InProgress, Closed, Diagnostics, WaitingParts, Scheduled, Inspection, Cancelled }
public enum RepairSeverity { Minor, Normal, High, Urgent }

public sealed record Machine(Guid Id, string Inventory, string Category, string Manufacturer, string Model,
    int Year, decimal InitialHours, decimal InitialKm, DateOnly Commissioned, MachineStatus Status,
    Guid? DepartmentId, Guid? EmployeeId, string Serial, string Registration, string Location, string Notes,
    DateOnly? Purchased = null, long PurchasePrice = 0, string Specifications = "");
public sealed record Department(Guid Id, string Name);
public sealed record Employee(Guid Id, string Name, string Position, Guid DepartmentId, string Phone);
public sealed record Usage(Guid Id, Guid MachineId, Guid EmployeeId, DateTime Start, DateTime End,
    decimal StartHours, decimal EndHours, decimal Kilometers, decimal Area, decimal FuelLiters, string Operation);
public sealed record Rule(Guid Id, string Name, string Category, string Model, decimal? Hours,
    decimal? Kilometers, int? Days, int? SeasonMonth, int? SeasonDay, string Checklist,
    long PlannedCost, string Source, int EstimatedMinutes = 60);
public sealed record Work(Guid Id, Guid MachineId, Guid? RuleId, Guid? EmployeeId, string Title,
    WorkStatus Status, DateOnly? Assigned, DateOnly? Completed, decimal? CompletionHours,
    decimal? CompletionKm, long Cost, string Notes, int? StartMinute = null, int PlannedMinutes = 60,
    int? ActualMinutes = null, string? ChecklistSnapshot = null, string ChecklistEvidence = "", long? PlannedCost = null);
public sealed record WorkEvent(Guid Id, Guid WorkId, DateOnly Date, string Action, string Reason);
public sealed record Repair(Guid Id, Guid MachineId, Guid? EmployeeId, string Description, DateOnly Opened,
    DateOnly? Closed, RepairStatus Status, long Cost, RepairSeverity Severity = RepairSeverity.Normal,
    Guid? ReportedBy = null, DateOnly? Started = null, string Cause = "", string Result = "",
    decimal? DowntimeHours = null, string SuspectedCause = "")
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Active => Status is not (RepairStatus.Closed or RepairStatus.Cancelled);
}
public sealed record Part(Guid Id, string Code, string Name, string Unit, int Opening, int Minimum, long UnitPrice,
    Guid? SupplierId, string Category = "", string Location = "", string CompatibleModels = "");
public sealed record Supplier(Guid Id, string Name, string Contact);
public sealed record StockMove(Guid Id, Guid PartId, int Delta, string Kind, Guid? WorkId, Guid? RepairId,
    long Cost, DateOnly Day);
public sealed record Reservation(Guid Id, Guid PartId, int Quantity, Guid WorkId, bool Released);
public sealed record Expense(Guid Id, Guid MachineId, DateOnly Day, string Category, long Amount, decimal FuelLiters,
    string? FuelKind = null, long? FuelUnitPrice = null, decimal? MeterHours = null, Guid? EmployeeId = null);
public sealed record Attachment(Guid Id, Guid MachineId, Guid? WorkId, Guid? RepairId, string Name,
    string MimeType, DateOnly Added, byte[] Content);
public sealed record AuditEntry(Guid Id, DateTimeOffset Time, string Actor, string Command);

public sealed record PlanningPolicy(Guid Id, int AveragingDays, int WarningDays, int WarningPercent,
    long DowntimeKopecksPerHour)
{
    public static readonly Guid Key = new("841bc765-c67c-405c-a979-4a36a13ba447");
    public static readonly PlanningPolicy Default = new(Key,30,7,10,0);
}

public sealed class Fleet
{
    public long Revision { get; set; }
    public List<Machine> Machines { get; init; } = [];
    public List<Department> Departments { get; init; } = [];
    public List<Employee> Employees { get; init; } = [];
    public List<Usage> Usage { get; init; } = [];
    public List<Rule> Rules { get; init; } = [];
    public List<Work> Work { get; init; } = [];
    public List<WorkEvent> WorkEvents { get; init; } = [];
    public List<Repair> Repairs { get; init; } = [];
    public List<Part> Parts { get; init; } = [];
    public List<Supplier> Suppliers { get; init; } = [];
    public List<StockMove> Stock { get; init; } = [];
    public List<Reservation> Reservations { get; init; } = [];
    public List<Expense> Expenses { get; init; } = [];
    public List<PlanningPolicy> Settings { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public PlanningPolicy Policy => Settings.Find(x=>x.Id==PlanningPolicy.Key) ?? PlanningPolicy.Default;
    public List<Attachment> Attachments { get; init; } = [];
    public List<AuditEntry> Audit { get; init; } = [];

    public decimal Hours(Machine m) => Usage.Where(u => u.MachineId == m.Id)
        .Select(u => u.EndHours).DefaultIfEmpty(m.InitialHours).Max();
    public decimal Kilometers(Machine m) => m.InitialKm + Usage.Where(u => u.MachineId == m.Id).Sum(u => u.Kilometers);
    public decimal KilometersAt(Machine m, DateOnly day) => m.InitialKm +
        Usage.Where(u => u.MachineId == m.Id && DateOnly.FromDateTime(u.End) <= day).Sum(u => u.Kilometers);
    public int Balance(Part p) => p.Opening + Stock.Where(s => s.PartId == p.Id).Sum(s => s.Delta);
    public int Available(Part p) => Balance(p) - Reservations.Where(r => r.PartId == p.Id && !r.Released).Sum(r => r.Quantity);
}

public sealed class RuleViolation(string message) : Exception(message);
