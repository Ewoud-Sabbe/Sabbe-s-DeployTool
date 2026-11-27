using Microsoft.Win32;

namespace DeployTool.Core.Services;

/// <summary>
/// Asks Windows itself whether a restart is pending — catches what individual exit codes miss
/// (e.g. an .exe installer that returns 0 but scheduled work for the next boot).
/// PendingFileRenameOperations is deliberately not checked: it's often left stale and would
/// make nearly every pc look like it needs a restart.
/// </summary>
public static class PendingRebootDetector
{
    public static bool IsRebootPending()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            return KeyExists(hklm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                || KeyExists(hklm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        }
        catch
        {
            return false;
        }
    }

    private static bool KeyExists(RegistryKey root, string subKey)
    {
        using var key = root.OpenSubKey(subKey);
        return key is not null;
    }
}
