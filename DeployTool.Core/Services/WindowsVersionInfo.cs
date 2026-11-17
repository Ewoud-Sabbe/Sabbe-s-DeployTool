using Microsoft.Win32;

namespace DeployTool.Core.Services;

/// <summary>Reads the running Windows edition/version, e.g. "Windows 11 Pro, versie 26H2 (build 26300.9711)".</summary>
public static class WindowsVersionInfo
{
    public static string GetDisplayString()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null) return "Windows (versie onbekend)";

            var productName = key.GetValue("ProductName") as string ?? "Windows";
            var displayVersion = key.GetValue("DisplayVersion") as string ?? key.GetValue("ReleaseId") as string;
            var buildText = key.GetValue("CurrentBuildNumber") as string ?? key.GetValue("CurrentBuild") as string;
            var ubr = key.GetValue("UBR") is int u ? u : (int?)null;

            // Windows 11 still reports "Windows 10 ..." in ProductName — the build number (22000+)
            // is the only reliable way to tell them apart.
            if (int.TryParse(buildText, out var build) && build >= 22000 &&
                productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
            {
                productName = "Windows 11" + productName.Substring("Windows 10".Length);
            }

            var result = productName;
            if (!string.IsNullOrEmpty(displayVersion)) result += $", versie {displayVersion}";
            if (!string.IsNullOrEmpty(buildText)) result += ubr is null ? $" (build {buildText})" : $" (build {buildText}.{ubr})";
            return result;
        }
        catch
        {
            return "Windows (versie onbekend)";
        }
    }
}
