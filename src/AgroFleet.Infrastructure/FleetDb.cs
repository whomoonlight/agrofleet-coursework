using AgroFleet.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AgroFleet.Infrastructure;

public sealed class FleetDb(DbContextOptions<FleetDb> options) : DbContext(options)
{
    internal DbSet<Checkpoint> Checkpoints => Set<Checkpoint>();
    internal DbSet<StoredOperation> Operations => Set<StoredOperation>();

    internal DbSet<StoredDelta> Changes => Set<StoredDelta>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Machine>().ToTable("equipment").HasIndex(x => x.Inventory).IsUnique();
        b.Entity<Department>().ToTable("departments");
        b.Entity<Employee>().ToTable("employees");
        b.Entity<Usage>().ToTable("usage_logs").HasIndex(x => new { x.MachineId, x.Start });
        b.Entity<Rule>().ToTable("maintenance_rules");
        b.Entity<Work>().ToTable("maintenance_tasks").HasIndex(x => new { x.MachineId, x.RuleId, x.Status });
        b.Entity<WorkEvent>().ToTable("maintenance_history");
        b.Entity<Repair>().ToTable("repair_orders");
        b.Entity<Part>().ToTable("spare_parts").HasIndex(x => x.Code).IsUnique();
        b.Entity<Supplier>().ToTable("suppliers");
        b.Entity<StockMove>().ToTable("stock_transactions").HasIndex(x => x.PartId);
        b.Entity<Reservation>().ToTable("stock_reservations");
        b.Entity<Expense>().ToTable("expenses").HasIndex(x => x.Day);
        b.Entity<Attachment>().ToTable("equipment_attachments").Property(x=>x.Content).Metadata.SetValueComparer(
            new ValueComparer<byte[]>((a,b)=>a == b || a != null && b != null && a.SequenceEqual(b),
                a=>a.Length, a=>a.ToArray()));
        b.Entity<Attachment>().HasOne<Machine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Attachment>().HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Attachment>().HasOne<Repair>().WithMany().HasForeignKey(x => x.RepairId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<PlanningPolicy>().ToTable("planning_settings");
        b.Entity<AuditEntry>().ToTable("audit_log");
        b.Entity<StoredDelta>().ToTable("fleet_changes").HasKey(x=>x.Version);
        b.Entity<Checkpoint>().ToTable("fleet_checkpoint").Property(x => x.Version).IsConcurrencyToken();
        b.Entity<StoredOperation>().ToTable("sync_operations").HasIndex(x => x.Version);
        b.Entity<Machine>().HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Machine>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Employee>().HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Usage>().HasOne<Machine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Usage>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Work>().HasOne<Machine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Work>().HasOne<Rule>().WithMany().HasForeignKey(x => x.RuleId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Work>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<WorkEvent>().HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Repair>().HasOne<Machine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Repair>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Repair>().HasOne<Employee>().WithMany().HasForeignKey(x=>x.ReportedBy).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Part>().HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<StockMove>().HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<StockMove>().HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<StockMove>().HasOne<Repair>().WithMany().HasForeignKey(x => x.RepairId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Reservation>().HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Reservation>().HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Expense>().HasOne<Machine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.NoAction);
        b.Entity<Expense>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        if (Database.IsNpgsql())
        {
            b.Entity<Usage>().Property(x => x.Start).HasColumnType("timestamp without time zone");
            b.Entity<Usage>().Property(x => x.End).HasColumnType("timestamp without time zone");
        }
    }
}

internal sealed class Checkpoint
{
    public int Id { get; set; }
    public long Version { get; set; }
}

internal sealed class StoredOperation
{
    public Guid Id { get; set; }
    public long Version { get; set; }
    public string Body { get; set; } = "";
    public string Actor { get; set; } = "";
    public bool Pending { get; set; }
}

internal sealed class StoredDelta
{
    public long Version { get; set; }
    public string Body { get; set; } = "";
}
