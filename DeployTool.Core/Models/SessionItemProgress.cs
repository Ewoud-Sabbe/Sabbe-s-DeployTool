namespace DeployTool.Core.Models;

public sealed record SessionItemProgress(SessionItem Item, ItemStatus Status, string? ErrorMessage = null, bool RebootRequired = false)
{
    /// <summary>
    /// True for a live activity update of a running item (see <see cref="Activity"/>): no status
    /// change, nothing to log. <see cref="Activity"/> null then means "clear the activity line".
    /// </summary>
    public bool IsActivityUpdate { get; init; }

    public SettingActivity? Activity { get; init; }
}
