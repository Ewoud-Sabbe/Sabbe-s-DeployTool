using System.Globalization;
using System.Text.RegularExpressions;

namespace DeployTool.Core.Services;

/// <summary>How many different pc's were prepared in a period, plus the most recent ones.</summary>
public sealed record DeploymentStatistics(int Today, int ThisWeek, int ThisMonth, int ThisYear, IReadOnlyList<RecentDeployment> Recent);

/// <summary>A pc's latest session start, e.g. for the "Laatst voorbereid" list.</summary>
public sealed record RecentDeployment(string Pc, DateTime StartedAt)
{
    public string WhenText => StartedAt.Date == DateTime.Today
        ? $"vandaag {StartedAt:HH:mm}"
        : StartedAt.Date == DateTime.Today.AddDays(-1)
            ? $"gisteren {StartedAt:HH:mm}"
            : StartedAt.ToString("d MMM HH:mm", CultureInfo.GetCultureInfo("nl-BE"));
}

/// <summary>
/// Counts prepared pc's from the session-log file names on the share
/// (Logs\{computernaam}_{yyyyMMdd_HHmmss}.log) — so the full history is there from day one, with
/// no extra file that several pc's would have to write to at the same time. A log only exists
/// once a session (or retry) was started on that pc. A pc counts once per period, however many
/// sessions it had.
/// </summary>
public sealed class DeploymentStatisticsService(ShareLayout layout)
{
    private const int RecentCount = 5;
    private static readonly Regex SessionLogName = new(@"^(?<pc>.+)_(?<stamp>\d{8}_\d{6})\.log$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public Task<DeploymentStatistics> LoadAsync(CancellationToken ct = default) =>
        Task.Run(() => Compute(EnumerateSessions(), DateTime.Today), ct);

    private IEnumerable<(string Pc, DateTime StartedAt)> EnumerateSessions()
    {
        if (!Directory.Exists(layout.LogsDir)) yield break;
        foreach (var path in Directory.EnumerateFiles(layout.LogsDir, "*.log"))
        {
            var match = SessionLogName.Match(Path.GetFileName(path));
            // Saved msiexec logs ("{naam}_msiexec_{tijd}.log") have no date part and don't match.
            if (!match.Success) continue;
            if (!DateTime.TryParseExact(match.Groups["stamp"].Value, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startedAt))
                continue;
            yield return (match.Groups["pc"].Value.ToUpperInvariant(), startedAt);
        }
    }

    internal static DeploymentStatistics Compute(IEnumerable<(string Pc, DateTime StartedAt)> sessions, DateTime today)
    {
        var all = sessions.ToList();

        // Week starts on Monday (Belgium).
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var yearStart = new DateTime(today.Year, 1, 1);

        var thisYear = all.Where(s => s.StartedAt.Date >= yearStart && s.StartedAt.Date <= today).ToList();
        int Distinct(DateTime from) => thisYear.Where(s => s.StartedAt.Date >= from).Select(s => s.Pc).Distinct().Count();

        var recent = all
            .GroupBy(s => s.Pc)
            .Select(g => new RecentDeployment(g.Key, g.Max(s => s.StartedAt)))
            .OrderByDescending(r => r.StartedAt)
            .Take(RecentCount)
            .ToList();

        return new DeploymentStatistics(
            Today: Distinct(today),
            ThisWeek: Distinct(weekStart),
            ThisMonth: Distinct(monthStart),
            ThisYear: Distinct(yearStart),
            Recent: recent);
    }
}
