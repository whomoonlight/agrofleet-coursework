using AgroFleet.Application;
using AgroFleet.Domain;
using Xunit;

namespace AgroFleet.UnitTests;

public sealed class WorkflowTests
{
    private static readonly DateOnly Day=new(2026,12,16);

    [Fact]
    public void RequiredChecklistAndSchedulingProtectTheWorkCycle()
    {
        var fleet=FleetDemo.Create(Day);
        var service=new FleetOperations();
        var job=fleet.Work.First(w=>w.Status==WorkStatus.Scheduled);
        var todayJob=new Schedule(job.Id,job.EmployeeId,Day,"Согласовано",600,90);
        Apply("work.schedule",todayJob);
        var overlap=new Work(Guid.NewGuid(),job.MachineId, null,null,"Вторая работа",WorkStatus.Scheduled,Day,
            null,null,null,0,"",630,30);
        Assert.Throws<RuleViolation>(()=>Apply("work.manual",overlap));
        Apply("work.manual",overlap with { StartMinute=690 });
        string[] required=Checklist.Required(fleet,job);
        Assert.NotEmpty(required);
        Assert.Throws<RuleViolation>(()=>Apply("work.complete",new Complete(job.Id,0,"")));
        Apply("work.complete",new Complete(job.Id,0,"Исправна",ActualMinutes:45,Checked:required));
        var finished=fleet.Work.Single(w=>w.Id==job.Id);
        Assert.Equal(45,finished.ActualMinutes);
        Assert.Contains(required[0],finished.ChecklistEvidence);
        Assert.Single(fleet.Work,w=>w.MachineId==job.MachineId && w.RuleId==job.RuleId && w.Status==WorkStatus.Scheduled);

        void Apply<T>(string kind,T input)=>service.Apply(fleet,FleetOperations.New(fleet,kind,input,Day),"Тест");
    }

    [Fact]
    public void DeltaContainsOnlyChangedRecordsAndDeletion()
    {
        var f=FleetDemo.Create(Day);
        var before=FleetChanges.Snapshot(f);
        var baseFleet=FleetDemo.Create(Day);
        var machine=f.Machines[0];
        var supplier=f.Suppliers[0];
        f.Machines[0]=machine with { Notes="Изменено А" };
        f.Revision=1;
        var one=FleetChanges.Build(before,f);
        Assert.Equal(machine.Id,Assert.Single(one.Tables["machines"]).Id);
        Assert.Single(one.Tables);
        before=FleetChanges.Snapshot(f);
        f.Suppliers.RemoveAt(0);
        f.Revision=2;
        var two=FleetChanges.Build(before,f);
        var sync=FleetChanges.Apply(baseFleet,FleetChanges.Merge(0,[one,two]));
        Assert.Equal(2,sync.Revision);
        Assert.Equal("Изменено А",sync.Machines.Single(x=>x.Id==machine.Id).Notes);
        Assert.DoesNotContain(sync.Suppliers,x=>x.Id==supplier.Id);
    }

    [Fact]
    public void IndustrialQrUsesOnlyEquipmentIdentifierAndRejectsOtherLinks()
    {
        var fleet=FleetDemo.Create(Day);
        var machine=fleet.Machines[0];
        Assert.Equal(machine,MachineLocator.ResolveQr(fleet,MachineLocator.Payload(machine.Id)));
        Assert.Equal(machine,MachineLocator.ResolveTyped(fleet,machine.Inventory.ToLowerInvariant()));
        Assert.Throws<RuleViolation>(()=>MachineLocator.ResolveQr(fleet,"https://example.com/qr"));
        Assert.Throws<RuleViolation>(()=>MachineLocator.ResolveQr(fleet,MachineLocator.Payload(Guid.NewGuid())));
    }

    [Fact]
    public void PeriodAnalyticsMergesOverlappingDowntimeAndAppliesConfiguredTariff()
    {
        var f=FleetDemo.Create(Day);
        f.Repairs.Clear();
        var m=f.Machines.First(x=>x.Status==MachineStatus.Ready);
        f.Settings.Add(new(PlanningPolicy.Key,14,9,20,10_000));
        f.Repairs.Add(new(Guid.NewGuid(),m.Id,null,"A",Day,Day,RepairStatus.Closed,0,Started:Day,DowntimeHours:8));
        f.Repairs.Add(new(Guid.NewGuid(),m.Id,null,"B",Day,Day,RepairStatus.Closed,0,Started:Day,DowntimeHours:3));
        var summary=PeriodAnalytics.Calculate(f,Day,Day,Day);
        Assert.Equal(8m,summary.DowntimeHours);
        Assert.Equal(80_000L,summary.DowntimeCost);
        Assert.Equal((40m*24-8)/(40m*24),summary.Readiness);
        Assert.Null(PeriodAnalytics.Calculate(new Fleet(),Day,Day,Day).RublesPerHour);
    }

    [Fact]
    public void CsvSupportsMappingNonstandardHeaderNames()
    {
        const string csv="номер;тип;марка;модель;год;часы;путь;дата\nAF-5;Трактор;МТЗ;Т-5;2020;330;0;2024-01-01";
        var header=PortableData.CsvHeader(csv);
        var map=PortableData.MachineColumns.Zip(header).ToDictionary(x=>x.First,x=>x.Second);
        var result=PortableData.ReadMachines(csv,new Fleet(),Day,map);
        Assert.Empty(result.Errors);
        Assert.Equal("AF-5",Assert.Single(result.Machines).Inventory);
    }
}
