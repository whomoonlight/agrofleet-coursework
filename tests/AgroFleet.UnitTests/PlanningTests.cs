using AgroFleet.Application;
using AgroFleet.Domain;
using Xunit;

namespace AgroFleet.UnitTests;

public sealed class PlanningTests
{
    private static readonly DateOnly Today = new(2026,12,16);
    private static readonly DateOnly Start = Today.AddDays(-40);
    private static Machine Example() => new(Guid.NewGuid(),"Л-001","Трактор","Учебный","Модель",
        2020,100,10,Start,MachineStatus.Ready,null,null,"","","","");
    private static Rule Interval(decimal? hours = 20, decimal? km = null, int? days = null) =>
        new(Guid.NewGuid(),"ТО-1","","",hours,km,days,null,null,"",0,"Учебный");

    [Fact]
    public void HourLimitUsesBaselineAndNeedsDataForPrediction()
    {
        var result = new MaintenancePlanningService().Calculate(new Fleet(),Example(),Interval(),Today);
        Assert.Equal(120m,result.HourLimit);
        Assert.Equal(20m,result.HourRemaining);
        Assert.Null(result.Forecast);
    }

    [Fact]
    public void CalendarLimitAndForecastUseEarliestThreshold()
    {
        var machine=Example();
        var f=new Fleet();
        f.Usage.Add(Usage(machine,Today.AddDays(-3),100,110));
        f.Usage.Add(Usage(machine,Today.AddDays(-1),110,119));
        var result=new MaintenancePlanningService().Calculate(f,machine,Interval(20,30,43),Today);
        Assert.Equal(Today.AddDays(3),result.CalendarLimit);
        Assert.Equal(Today.AddDays(2),result.Forecast);
        Assert.Equal(Urgency.Approaching,result.Urgency);
    }

    [Fact]
    public void MissedCalendarThresholdStaysOverdue()
    {
        var result=new MaintenancePlanningService().Calculate(new Fleet(),Example(),Interval(days:30),Today);
        Assert.Equal(Today.AddDays(-10),result.CalendarLimit);
        Assert.Equal(Urgency.Overdue,result.Urgency);
    }

    [Fact]
    public void SeasonDateAndMileageAreSeparateLimits()
    {
        var m=Example();var f=new Fleet();
        f.Usage.Add(Usage(m,Today.AddDays(-1),100,105) with { Kilometers=21 });
        var r=Interval(null,20) with { SeasonMonth=12, SeasonDay=20 };
        var result=new MaintenancePlanningService().Calculate(f,m,r,Today);
        Assert.Equal(new DateOnly(2026,12,20),result.CalendarLimit);
        Assert.Equal(-1m,result.KmRemaining);
        Assert.Equal(Urgency.Overdue,result.Urgency);
    }

    [Fact]
    public void CompletionStartsNextCycleOnlyOnce()
    {
        var f=new Fleet();var m=Example();var r=Interval();
        var svc=new FleetOperations();
        svc.Apply(f,FleetOperations.New(f,"machine.save",m,Today),"Тест");
        svc.Apply(f,FleetOperations.New(f,"rule.save",r,Today),"Тест");
        var first=Assert.Single(f.Work);
        svc.Apply(f,FleetOperations.New(f,"plan.refresh",0,Today),"Тест");
        Assert.Single(f.Work);
        svc.Apply(f,FleetOperations.New(f,"work.complete",new Complete(first.Id,0,""),Today),"Тест");
        Assert.Single(f.Work,w=>w.Status==WorkStatus.Completed);
        Assert.Single(f.Work,w=>w.Status==WorkStatus.Scheduled);
    }

    [Fact]
    public void SequenceAndNegativeMeterChecksRejectInvalidLog()
    {
        var f = FleetDemo.Create(Today);
        var m = f.Machines[0];
        var usage = Usage(m,Today,1230,1250) with { EmployeeId=f.Employees[0].Id };
        var svc = new FleetOperations();
        Assert.Throws<RuleViolation>(()=>svc.Apply(f,FleetOperations.New(f,"usage.save",usage with { FuelLiters=-1 },Today),"Тест"));
        Assert.Throws<RuleViolation>(()=>svc.Apply(f,FleetOperations.New(f,"usage.save",usage,Today),"Тест"));
        Assert.Equal(0,f.Revision);
    }

    [Fact]
    public void DemoCountsAndReadinessUseCurrentData()
    {
        var f=FleetDemo.Create(Today);
        var result=Analytics.Calculate(f,Today);
        Assert.Equal(40,result.Total);
        Assert.Equal(70,f.Parts.Count);
        Assert.Equal(20,f.Employees.Count);
        Assert.Equal(5,f.Departments.Count);
        Assert.Equal(280,f.Usage.Count);
        Assert.Equal(36m/40,result.Readiness);
        Assert.Null(Analytics.Calculate(new Fleet(),Today).Readiness);
    }

    private static Usage Usage(Machine machine, DateOnly day, decimal start, decimal end) =>
        new(Guid.NewGuid(),machine.Id,Guid.NewGuid(),day.ToDateTime(new(8,0)),day.ToDateTime(new(15,0)),start,end,0,0,0,"Тест");
}
