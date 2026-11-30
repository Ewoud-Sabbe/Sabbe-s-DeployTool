using System.Diagnostics;

namespace DeployTool.Core.Services;

/// <summary>.NET Framework has no Process.Kill(entireProcessTree) — taskkill /T does the same.</summary>
internal static class ProcessTreeKiller
{
    public static void TryKill(Process process, SessionLogger? logger)
    {
        try
        {
            if (process.HasExited) return;
            using var taskkill = Process.Start(new ProcessStartInfo("taskkill.exe", $"/PID {process.Id} /T /F")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            taskkill?.WaitForExit(15_000);
            if (!process.HasExited) process.Kill();
        }
        catch (Exception ex)
        {
            logger?.WriteLine($"Kon het vastgelopen proces niet stoppen: {ex.Message}");
        }
    }
}
