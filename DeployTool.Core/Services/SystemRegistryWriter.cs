using Microsoft.Win32;

namespace DeployTool.Core.Services;

/// <summary>
/// Writes HKLM registry values that only SYSTEM may change. Some keys (e.g. Windows Ready Print's
/// DriverRanking) are read-only even for Administrators because Windows normally writes them via a
/// system service. We run reg.exe once as SYSTEM through a short-lived scheduled task, then delete it.
/// </summary>
public static class SystemRegistryWriter
{
    public static async Task SetDwordAsync(string hklmSubKey, string valueName, int value, CancellationToken ct = default)
    {
        if (ReadDword(hklmSubKey, valueName) == value) return;

        var taskName = "DeployTool_RegWrite_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        // Inside /TR the inner quotes must be escaped as \" for schtasks' own argument parsing.
        var command = $"reg.exe add \\\"HKLM\\{hklmSubKey}\\\" /v {valueName} /t REG_DWORD /d {value} /f /reg:64";

        try
        {
            await SettingsCatalogService.RunAsync("schtasks.exe",
                $"/Create /TN \"{taskName}\" /TR \"{command}\" /SC ONCE /ST 00:00 /RU SYSTEM /RL HIGHEST /F", ct);
            await SettingsCatalogService.RunAsync("schtasks.exe", $"/Run /TN \"{taskName}\"", ct);

            // The task runs asynchronously — poll the (readable) value until it lands.
            for (var i = 0; i < 40; i++)
            {
                await Task.Delay(250, ct);
                if (ReadDword(hklmSubKey, valueName) == value) return;
            }

            throw new InvalidOperationException(
                $"Registerwaarde HKLM\\{hklmSubKey}\\{valueName} werd niet op {value} gezet (taak als SYSTEM had na 10 s geen effect).");
        }
        finally
        {
            try { await SettingsCatalogService.RunAsync("schtasks.exe", $"/Delete /TN \"{taskName}\" /F", CancellationToken.None); }
            catch { /* best effort: task may never have been created */ }
        }
    }

    private static int? ReadDword(string hklmSubKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(hklmSubKey);
        return key?.GetValue(valueName) as int?;
    }
}
