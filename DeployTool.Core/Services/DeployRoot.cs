namespace DeployTool.Core.Services;

/// <summary>
/// Finds and prepares the deploy folder: the folder with Installers\, Shortcuts\, Config\ and Logs\.
/// By default that is the folder next to the app, so the whole thing works from a USB stick or a plain
/// folder. A fileserver share works too: pass its UNC path as the first argument or in DEPLOYTOOL_ROOT.
/// </summary>
public static class DeployRoot
{
    public const string EnvironmentVariable = "DEPLOYTOOL_ROOT";

    private static readonly string[] Markers = ["Installers", "Shortcuts", "Config"];

    /// <summary>
    /// The app's own folder, or its parent when the app sits in an App\ subfolder of a filled deploy
    /// folder. If neither looks like a deploy folder yet, the app's own folder (first run).
    /// </summary>
    public static string FindNextToApp(string appDir)
    {
        appDir = Path.GetFullPath(appDir);
        if (LooksLikeRoot(appDir)) return appDir;

        var parent = Directory.GetParent(appDir.TrimEnd(Path.DirectorySeparatorChar))?.FullName;
        if (parent is not null && LooksLikeRoot(parent)) return parent;

        return appDir;
    }

    /// <summary>
    /// Fails with a clear message when the folder can't be reached, and creates the missing
    /// subfolders so a first run on an empty folder shows the expected layout.
    /// </summary>
    public static void EnsureReady(ShareLayout layout)
    {
        if (!Directory.Exists(layout.Root))
            throw new DirectoryNotFoundException($"De map '{layout.Root}' bestaat niet of is niet bereikbaar.");

        foreach (var dir in new[] { layout.InstallersDir, layout.ShortcutsDir, layout.ConfigDir, layout.LogsDir })
        {
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Read-only location (e.g. a share without write access): the app can still read what's there.
            }
        }
    }

    private static bool LooksLikeRoot(string dir) => Markers.Any(m => Directory.Exists(Path.Combine(dir, m)));
}
