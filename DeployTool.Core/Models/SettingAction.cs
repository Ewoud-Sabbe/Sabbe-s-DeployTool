namespace DeployTool.Core.Models;

/// <summary>A hardcoded Windows-setting action. Add new entries in SettingsCatalogService — no JSON involved.</summary>
public sealed class SettingAction
{
    public required string Name { get; init; }
    public bool DefaultSelected { get; init; }

    /// <summary>When it runs in the session. Most settings don't depend on anything and run first.</summary>
    public SettingPhase Phase { get; init; } = SettingPhase.BeforeInstallers;

    public required Func<SettingContext, Task> Execute { get; init; }
}

public enum SettingPhase
{
    /// <summary>Before the installers (default) — fast, independent settings.</summary>
    BeforeInstallers,

    /// <summary>After all installers, in catalog order — for settings that need installed software, or Windows Update.</summary>
    AfterInstallers
}

/// <summary>What a running setting can use: cancellation, the session log, and a way to flag a needed restart.</summary>
public sealed class SettingContext(CancellationToken token, Action<string> log)
{
    public CancellationToken Token { get; } = token;

    public bool RebootRequested { get; private set; }

    public void Log(string message) => log(message);

    public void RequestReboot() => RebootRequested = true;
}
