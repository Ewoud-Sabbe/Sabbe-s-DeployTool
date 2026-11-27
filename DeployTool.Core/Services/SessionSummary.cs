using DeployTool.Core.Models;

namespace DeployTool.Core.Services;

/// <summary>End-of-session tally, shown in the app and written to the session log.</summary>
public sealed class SessionSummary
{
    public int Succeeded { get; private init; }
    public int Failed { get; private init; }
    public int AlreadyInstalled { get; private init; }
    public int NotRun { get; private init; }
    public IReadOnlyList<string> FailedNames { get; private init; } = [];
    public IReadOnlyList<string> RebootNames { get; private init; } = [];

    public bool HasFailures => Failed > 0;

    public static SessionSummary From(IEnumerable<SessionItem> selectedItems)
    {
        var items = selectedItems.ToList();
        return new SessionSummary
        {
            Succeeded = items.Count(i => i.Status == ItemStatus.Succeeded),
            Failed = items.Count(i => i.Status == ItemStatus.Failed),
            AlreadyInstalled = items.Count(i => i.Status == ItemStatus.AlreadyInstalled),
            NotRun = items.Count(i => i.Status is ItemStatus.Pending or ItemStatus.Running),
            FailedNames = items.Where(i => i.Status == ItemStatus.Failed).Select(i => i.Name).ToList(),
            RebootNames = items.Where(i => i.RebootRequired).Select(i => i.Name).ToList(),
        };
    }

    public string ToDisplayString()
    {
        var parts = new List<string> { $"{Succeeded} geslaagd" };
        if (Failed > 0) parts.Add($"{Failed} mislukt");
        if (AlreadyInstalled > 0) parts.Add($"{AlreadyInstalled} al geïnstalleerd");
        if (NotRun > 0) parts.Add($"{NotRun} niet uitgevoerd");
        var text = string.Join(", ", parts) + ".";
        if (FailedNames.Count > 0) text += " Mislukt: " + string.Join(", ", FailedNames) + ".";
        return text;
    }
}
