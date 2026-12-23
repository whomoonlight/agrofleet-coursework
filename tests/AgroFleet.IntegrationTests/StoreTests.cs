using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Infrastructure;
using Xunit;

namespace AgroFleet.IntegrationTests;

public sealed class StoreTests
{
    private static readonly DateOnly Day = new(2026,12,16);

    [Fact]
    public async Task ReopenSyncConflictAndIdempotency()
    {
        await using var folder=new TestFolder();
        var client=FleetStore.Sqlite(folder.File("device-a.db"));
        var other=FleetStore.Sqlite(folder.File("device-b.db"));
        var server=FleetStore.Sqlite(folder.File("server.db"));
        var demo=FleetDemo.Create(Day);
        await client.Initialize(demo);await other.Initialize(demo);await server.Initialize(demo);
        var m=(await client.Read()).Machines[1];
        var cmd=FleetOperations.New(await client.Read(),"machine.save",m with { Notes="Из офлайн-клиента" },Day);
        await client.Apply(cmd,"Инженер",true);
        var restarted=FleetStore.Sqlite(folder.File("device-a.db"));
        Assert.Equal(cmd.Id,(await restarted.Pending()).Single().Id);
        Assert.Contains(await restarted.Pending(),x=>x.ExpectedRevision==0);
        var receipt=await server.Apply(cmd,"Инженер",false);
        Assert.Equal(receipt,await server.Apply(cmd,"Инженер",false));
        var stale=FleetOperations.New(await other.Read(),"machine.save",m with { Notes="Ранние данные" },Day);
        var conflict=await Assert.ThrowsAsync<ConflictException>(()=>server.Apply(stale,"Другой инженер",false));
        Assert.Equal(1,conflict.Revision);
        await restarted.Acknowledge(cmd.Id);
        await other.ReplaceWith(await server.Read());
        Assert.Empty(await restarted.Pending());
        Assert.Equal("Из офлайн-клиента",(await other.Read()).Machines.Single(x=>x.Id==m.Id).Notes);
    }

    [Fact]
    public async Task CompletionAndWarehouseAreAtomic()
    {
        await using var folder=new TestFolder();
        var store=FleetStore.Sqlite(folder.File("test.db"));
        await store.Initialize(FleetDemo.Create(Day));
        var f=await store.Read();
        var p=f.Parts.First(x=>f.Available(x)>=3);
        int initialBalance=f.Balance(p);
        int initialAvailable=f.Available(p);
        var work=f.Work.First(x=>x.Status==WorkStatus.Scheduled);
        var reserve=new Reservation(Guid.NewGuid(),p.Id,2,work.Id,false);
        await store.Apply(FleetOperations.New(f,"stock.reserve",reserve,Day),"Механик",true);
        f=await store.Read();
        Assert.Equal(initialAvailable-2,f.Available(p));
        var check=Checklist.Required(f,work);
        var invalid=FleetOperations.New(f,"work.complete",new Complete(work.Id,0,"",[new(p.Id,initialBalance+1)],Checked:check),Day);
        await Assert.ThrowsAsync<RuleViolation>(()=>store.Apply(invalid,"Механик",true));
        f=await store.Read();
        Assert.Equal(initialAvailable-2,f.Available(p));
        Assert.Equal(WorkStatus.Scheduled,f.Work.Single(x=>x.Id==work.Id).Status);
        var ok=FleetOperations.New(f,"work.complete",new Complete(work.Id,0,"",[new(p.Id,2)],Checked:check),Day);
        await store.Apply(ok,"Механик",true);
        await store.Apply(ok,"Механик",true);
        f=await store.Read();
        Assert.Equal(initialBalance-2,f.Balance(p));
        Assert.Single(f.Stock,x=>x.WorkId==work.Id);
        Assert.Equal(WorkStatus.Completed,f.Work.Single(x=>x.Id==work.Id).Status);
    }

    [Fact]
    public async Task ServerRetainsVersionedDeltaForAnotherLocalClient()
    {
        await using var folder=new TestFolder();
        var server=FleetStore.Sqlite(folder.File("server-changes.db"),journalChanges:true);
        var client=FleetStore.Sqlite(folder.File("delta-client.db"));
        var demo=FleetDemo.Create(Day);
        await server.Initialize(demo);
        await client.Initialize(demo);
        var row=demo.Machines[0] with { Notes="Редакция для второго клиента" };
        await server.Apply(FleetOperations.New(demo,"machine.save",row,Day),"Инженер",false);
        var changes=await server.ChangesAfter(0);
        Assert.NotNull(changes);
        var fleet=FleetChanges.Apply(await client.Read(),changes);
        await client.ReplaceWith(fleet);
        Assert.Equal(row.Notes,(await client.Read()).Machines.Single(x=>x.Id==row.Id).Notes);
        Assert.Empty((await server.ChangesAfter(1))!.Tables);
    }

    private sealed class TestFolder : IAsyncDisposable
    {
        private readonly DirectoryInfo folder=Directory.CreateTempSubdirectory("agro-test-");
        public string File(string name)=>Path.Combine(folder.FullName,name);
        public ValueTask DisposeAsync()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            folder.Delete(true);
            return ValueTask.CompletedTask;
        }
    }
}
