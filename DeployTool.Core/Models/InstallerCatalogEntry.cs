namespace DeployTool.Core.Models;

/// <summary>An installer file found on the share, merged with its metadata (if configured).</summary>
public sealed class InstallerCatalogEntry
{
    public const int DefaultTimeoutMinutes = 30;

    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public bool IsConfigured { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string SilentArgs { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public bool DefaultSelected { get; init; }

    /// <summary>As configured; 0 means "use <see cref="DefaultTimeoutMinutes"/>".</summary>
    public int TimeoutMinutes { get; init; }
    public string ExtraSuccessExitCodes { get; init; } = string.Empty;

    public TimeSpan EffectiveTimeout => TimeSpan.FromMinutes(TimeoutMinutes > 0 ? TimeoutMinutes : DefaultTimeoutMinutes);

    /// <summary>Parses <see cref="ExtraSuccessExitCodes"/>; invalid parts are ignored.</summary>
    public IReadOnlyCollection<int> ParseExtraSuccessExitCodes() => ParseExitCodes(ExtraSuccessExitCodes);

    public static List<int> ParseExitCodes(string? text) =>
        (text ?? string.Empty)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p.Trim(), out var code) ? (int?)code : null)
            .Where(c => c is not null)
            .Select(c => c!.Value)
            .Distinct()
            .ToList();
}
