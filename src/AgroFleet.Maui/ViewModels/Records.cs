using System.Collections.ObjectModel;
using AgroFleet.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.ViewModels;

public sealed partial class Records(Workspace owner, string title) : ObservableObject
{
    public string Title => title;
    public ObservableCollection<Card> Items { get; } = [];
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string header = "";
    [ObservableProperty] private bool canAdd;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string error = "";
    public List<string> Filters { get; } = title switch
    {
        "Техника" => ["Все", "Исправна", "В ремонте", "На ТО", "Архив"],
        "Склад" => ["Все","Низкий остаток"],
        "Ремонт" => ["Активные", "Все", "Завершённые", "Отменённые"],
        "План ТО" => ["Открытые", "Все", "Выполненные", "Просроченные", "Ближайшие"],
        _ => ["Все"]
    };
    [ObservableProperty] private string? filter;
    partial void OnQueryChanged(string value) => Show();
    partial void OnFilterChanged(string? value) => Show();

    [RelayCommand]
    private async Task Refresh()
    {
        Busy = true;
        try { Error = ""; await owner.Refresh(); Show(); }
        catch (Exception e) { Error = Workspace.Explain(e); }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task Add()
    {
        try { await owner.Add(title); Show(); }
        catch (Exception e) { Error = Workspace.Explain(e); }
    }

    public void Show()
    {
        var cards = owner.BuildCards(title, Filter ?? Filters[0]);
        var q = Query.Trim();
        Items.Clear();
        foreach (var card in cards.Where(x => q.Length == 0 || (x.Title + " " + x.Detail).Contains(q, StringComparison.OrdinalIgnoreCase)))
            Items.Add(card);
        Header = Items.Count == 0 ? "Записей пока нет" : $"Показано записей: {Items.Count}";
        CanAdd = owner.CanAdd(title);
    }

    public async Task Appearing() => await Refresh();
}
