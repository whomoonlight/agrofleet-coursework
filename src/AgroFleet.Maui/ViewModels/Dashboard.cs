using System.Collections.ObjectModel;
using AgroFleet.Application;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.ViewModels;

public sealed record Metric(string Label,string Value,string Detail);
public sealed partial class Dashboard(Workspace vm) : ObservableObject
{
    [ObservableProperty] private string status = "";
    [ObservableProperty] private string mode = "";
    public ObservableCollection<Metric> Metrics { get; } = [];
    public ObservableCollection<Metric> Notices { get; } = [];
    [RelayCommand]
    private async Task Refresh()
    {
        try
        {
            await vm.Refresh();
            Mode = vm.IsDemo ? "Учебная база · данные на устройстве" : $"Серверный режим · версия {vm.State.Revision}";
            var result=Analytics.Calculate(vm.State,vm.Today);
            var values=new Metric[]
            {
                new("МАШИН В ПАРКЕ",result.Total.ToString(),$"Исправны {result.Ready} · ремонт {result.Repair} · ТО {result.Service}"),
                new("ГОТОВНОСТЬ",result.Readiness?.ToString("P0") ?? "—","Доля исправных среди активных"),
                new("СРОК НАСТУПИЛ",result.Overdue.ToString(),$"Приближается ТО: {result.Upcoming}"),
                new("РАСХОДЫ ЗА МЕСЯЦ",$"{result.MonthCost/100m:N0} ₽",$"Наработка парка: {result.Hours:N0} мч"),
                new("АКТИВНЫЙ РЕМОНТ",result.OpenRepairs.ToString(),"Открытые заявки и работы"),
                new("НИЗКИЙ ОСТАТОК",result.LowStock.ToString(),"Складские позиции у порога")
            };
            Metrics.Clear();
            foreach (var metric in values) Metrics.Add(metric);
            Notices.Clear();
            foreach(var w in Analytics.WorkPlan(vm.State,vm.Today).Where(w=>w.Work.Status is AgroFleet.Domain.WorkStatus.Scheduled or AgroFleet.Domain.WorkStatus.InProgress).Take(5))
                Notices.Add(new(w.Machine,w.Work.Title,Workspace.WorkState(w)));
            Status = "";
        }
        catch (Exception e) { Status = Workspace.Explain(e); }
    }

    public Task Appearing() => Refresh();
}
