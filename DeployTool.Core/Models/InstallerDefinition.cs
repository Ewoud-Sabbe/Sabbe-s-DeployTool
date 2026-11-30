namespace DeployTool.Core.Models;

/// <summary>Metadata stored in Config\installers.json in the deploy folder, keyed by FileName.</summary>
public sealed class InstallerDefinition
{
    public required string FileName { get; init; }
    public string DisplayName { get; set; } = string.Empty;
    public string SilentArgs { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool DefaultSelected { get; set; }

    /// <summary>Max minutes to wait for the installer. 0 (or missing in older JSON) = the default.</summary>
    public int TimeoutMinutes { get; set; }

    /// <summary>Extra exit codes that mean success for this installer, comma-separated (e.g. "1, 2").</summary>
    public string ExtraSuccessExitCodes { get; set; } = string.Empty;
}
