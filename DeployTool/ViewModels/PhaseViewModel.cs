using CommunityToolkit.Mvvm.ComponentModel;
using DeployTool.Core.Models;

namespace DeployTool.ViewModels;

/// <summary>The wizard's screens, in order. The selection screen is optional (only on request).</summary>
public enum AppScreen
{
    Start,
    Selection,
    Running,
    Summary
}

public enum StepState
{
    Todo,
    Active,
    Done
}

/// <summary>One step of the header stepper: Selectie · Installeren · Samenvatting.</summary>
public partial class StepViewModel(int number, string title) : ObservableObject
{
    public int Number { get; } = number;
    public string Title { get; } = title;
    public bool IsFirst => Number == 1;

    [ObservableProperty]
    private StepState state;
}

/// <summary>One block on the "Installeren" screen (e.g. "Software · 2 van 6 klaar"), in engine order.</summary>
public partial class PhaseViewModel(string title, int number, Func<SessionItem, bool> belongs) : ObservableObject
{
    public string Title { get; } = title;
    public int Number { get; } = number;

    [ObservableProperty]
    private ItemStatus status = ItemStatus.Pending;

    [ObservableProperty]
    private string detail = string.Empty;

    [ObservableProperty]
    private bool hasItems;

    public bool Belongs(SessionItem item) => belongs(item);

    /// <summary>Derives this phase's status and detail line from the items it contains.</summary>
    public void Update(IReadOnlyList<SessionItem> sessionItems)
    {
        var items = sessionItems.Where(belongs).ToList();
        HasItems = items.Count > 0;
        if (items.Count == 0) return;

        var done = items.Count(i => i.Status is ItemStatus.Succeeded or ItemStatus.Failed or ItemStatus.AlreadyInstalled);
        var failed = items.Count(i => i.Status == ItemStatus.Failed);
        var running = items.FirstOrDefault(i => i.Status == ItemStatus.Running);

        if (done == items.Count)
        {
            Status = failed > 0 ? ItemStatus.Failed : ItemStatus.Succeeded;
            Detail = failed > 0 ? $"{done - failed} gelukt, {failed} mislukt" : $"{done} van {items.Count} klaar";
        }
        else if (running is not null || done > 0)
        {
            Status = ItemStatus.Running;
            Detail = running is not null
                ? $"{done} van {items.Count} klaar · nu: {running.Name}"
                : $"{done} van {items.Count} klaar";
        }
        else
        {
            Status = ItemStatus.Pending;
            Detail = items.Count == 1 ? items[0].Name : $"{items.Count} items";
        }
    }
}
