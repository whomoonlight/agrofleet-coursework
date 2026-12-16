using System.Security.Cryptography;
using System.Text;
using IsolationLevel = System.Data.IsolationLevel;
using System.Text.Json;
using AgroFleet.Application;
using AgroFleet.Contracts;
using AgroFleet.Domain;
using Microsoft.EntityFrameworkCore;

namespace AgroFleet.Infrastructure;

public sealed class FleetStore(DbContextOptions<FleetDb> options,bool journalChanges=false) : IFleetStore
{
    private readonly FleetOperations service = new();
    private readonly SemaphoreSlim mutex = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private FleetDb Connect() => new(options);
    public static FleetStore Sqlite(string path,bool journalChanges=false) => new(new DbContextOptionsBuilder<FleetDb>()
        .UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString()).Options,journalChanges);
    public static FleetStore Postgres(string connection) => new(new DbContextOptionsBuilder<FleetDb>().UseNpgsql(connection).Options,true);

    public async Task Initialize(Fleet? demo, CancellationToken ct = default)
    {
        await mutex.WaitAsync(ct);
        try
        {
            await using var db = Connect();
            await SchemaMigrator.Apply(db, ct);
            if (await db.Checkpoints.AnyAsync(ct)) return;
            db.Checkpoints.Add(new() { Id = 1, Version = demo?.Revision ?? 0 });
            if (demo is not null) await Persist(db, demo, ct);
            await db.SaveChangesAsync(ct);
        }
        finally { mutex.Release(); }
    }

    public async Task<Fleet> Read(CancellationToken ct = default)
    {
        await using var db = Connect();
        await using var tx = await db.Database.BeginTransactionAsync(
            db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var version = await db.Checkpoints.Select(x => x.Version).SingleAsync(ct);
        return await Load(db, version, ct);
    }

    public async Task<Receipt> Apply(Operation command, string actor, bool queue, CancellationToken ct = default)
    {
        await mutex.WaitAsync(ct);
        try
        {
            await using var db = Connect();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            string body = JsonSerializer.Serialize(command, Json);
            string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
            var prior = await db.Operations.FindAsync([command.Id], ct);
            if (prior is not null)
            {
                if (prior.Actor != actor || (prior.Body != body && prior.Body != fingerprint))
                    throw new RuleViolation("Идентификатор уже связан с другой операцией.");
                return new(command.Id, prior.Version);
            }
            var checkpoint = await db.Checkpoints.SingleAsync(ct);
            var fleet = await Load(db, checkpoint.Version, ct);
            JsonElement before=journalChanges ? FleetChanges.Snapshot(fleet) : default;
            service.Apply(fleet, command, actor);
            // Фиксируем версию первой. При конфликте транзакция откатит все изменения.
            checkpoint.Version = fleet.Revision;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { throw new ConflictException(fleet.Revision); }
            await Persist(db, fleet, ct);
            if (journalChanges)
            {
                var delta=FleetChanges.Build(before,fleet);
                db.Changes.Add(new() {Version=fleet.Revision,Body=JsonSerializer.Serialize(delta,Json)});
                await db.Changes.Where(x=>x.Version<=fleet.Revision-32).ExecuteDeleteAsync(ct);
            }
            db.Operations.Add(new() { Id = command.Id, Version = fleet.Revision, Body = queue ? body : fingerprint, Pending = queue, Actor = actor });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(command.Id, fleet.Revision);
        }
        finally { mutex.Release(); }
    }

    public async Task<FleetDelta?> ChangesAfter(long after,CancellationToken ct=default)
    {
        await using var db=Connect();
        await using var tx=await db.Database.BeginTransactionAsync(
            db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable,ct);
        long now=await db.Checkpoints.Select(x=>x.Version).SingleAsync(ct);
        if (after<0 || after>now || now-after>32) return null;
        var changes=await db.Changes.Where(x=>x.Version>after && x.Version<=now).OrderBy(x=>x.Version)
            .Select(x=>x.Body).ToListAsync(ct);
        if (changes.Count!=now-after) return null;
        return FleetChanges.Merge(after,changes.Select(x=>JsonSerializer.Deserialize<FleetDelta>(x,Json)!).ToList());
    }

    public async Task<IReadOnlyList<Operation>> Pending(CancellationToken ct = default)
    {
        await using var db = Connect();
        var rows = await db.Operations.Where(x => x.Pending).OrderBy(x => x.Version).Select(x => x.Body).ToListAsync(ct);
        return rows.Select(s => JsonSerializer.Deserialize<Operation>(s, Json)!).ToList();
    }

    public async Task Acknowledge(Guid id, CancellationToken ct = default)
    {
        await mutex.WaitAsync(ct);
        try
        {
            await using var db = Connect();
            await db.Operations.Where(x => x.Id == id && x.Pending).ExecuteDeleteAsync(ct);
        }
        finally { mutex.Release(); }
    }

    public async Task ReplaceWith(Fleet state, bool discardPending = false, CancellationToken ct = default)
    {
        await mutex.WaitAsync(ct);
        try
        {
            await using var db = Connect();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (!discardPending && await db.Operations.AnyAsync(x => x.Pending, ct))
                throw new RuleViolation("Сначала отправьте локальные изменения.");
            var checkpoint = await db.Checkpoints.SingleAsync(ct);
            checkpoint.Version = state.Revision;
            if (discardPending) await db.Operations.Where(x => x.Pending).ExecuteDeleteAsync(ct);
            await Persist(db, state, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally { mutex.Release(); }
    }

    private static async Task<Fleet> Load(FleetDb db, long version, CancellationToken ct) => new()
    {
        Revision = version,
        Machines = await db.Set<Machine>().AsNoTracking().ToListAsync(ct),
        Departments = await db.Set<Department>().AsNoTracking().ToListAsync(ct),
        Employees = await db.Set<Employee>().AsNoTracking().ToListAsync(ct),
        Usage = await db.Set<Usage>().AsNoTracking().ToListAsync(ct),
        Rules = await db.Set<Rule>().AsNoTracking().ToListAsync(ct),
        Work = await db.Set<Work>().AsNoTracking().ToListAsync(ct),
        WorkEvents = await db.Set<WorkEvent>().AsNoTracking().ToListAsync(ct),
        Repairs = await db.Set<Repair>().AsNoTracking().ToListAsync(ct),
        Parts = await db.Set<Part>().AsNoTracking().ToListAsync(ct),
        Suppliers = await db.Set<Supplier>().AsNoTracking().ToListAsync(ct),
        Stock = await db.Set<StockMove>().AsNoTracking().ToListAsync(ct),
        Reservations = await db.Set<Reservation>().AsNoTracking().ToListAsync(ct),
        Expenses = await db.Set<Expense>().AsNoTracking().ToListAsync(ct),
        Settings = await db.Set<PlanningPolicy>().AsNoTracking().ToListAsync(ct),
        Attachments = await db.Set<Attachment>().AsNoTracking().ToListAsync(ct),
        Audit = await db.Set<AuditEntry>().AsNoTracking().ToListAsync(ct)
    };

    private static async Task Persist(FleetDb db, Fleet f, CancellationToken ct)
    {
        await Diff(db, f.Machines, x => x.Id, ct);
        await Diff(db, f.Departments, x => x.Id, ct);
        await Diff(db, f.Employees, x => x.Id, ct);
        await Diff(db, f.Usage, x => x.Id, ct);
        await Diff(db, f.Rules, x => x.Id, ct);
        await Diff(db, f.Work, x => x.Id, ct);
        await Diff(db, f.WorkEvents, x => x.Id, ct);
        await Diff(db, f.Repairs, x => x.Id, ct);
        await Diff(db, f.Parts, x => x.Id, ct);
        await Diff(db, f.Suppliers, x => x.Id, ct);
        await Diff(db, f.Stock, x => x.Id, ct);
        await Diff(db, f.Reservations, x => x.Id, ct);
        await Diff(db, f.Expenses, x => x.Id, ct);
        await Diff(db, f.Settings, x => x.Id, ct);
        await Diff(db, f.Attachments, x => x.Id, ct);
        await Diff(db, f.Audit, x => x.Id, ct);
    }

    private static async Task Diff<T>(FleetDb db, List<T> next, Func<T, Guid> key, CancellationToken ct) where T : class
    {
        var set = db.Set<T>();
        var entities = (await set.ToListAsync(ct)).ToDictionary(key);
        foreach (var row in next)
        {
            if (entities.Remove(key(row), out var old)) db.Entry(old).CurrentValues.SetValues(row);
            else set.Add(row);
        }
        set.RemoveRange(entities.Values);
    }
}
