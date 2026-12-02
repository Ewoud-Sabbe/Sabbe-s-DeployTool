using System.Windows;
using Microsoft.Win32;

namespace DeployTool;

/// <summary>
/// Dark (default) or light colours. Swaps the palette dictionary at index 0 of the application
/// resources; everything that uses a colour refers to it with DynamicResource, so the whole app
/// follows at once. The choice is remembered per user in HKCU.
/// </summary>
public static class ThemeManager
{
    private const string RegistryPath = @"Software\Sabbetech\DeployTool";
    private const string RegistryValue = "Theme";

    private static readonly Uri DarkPalette = new("pack://application:,,,/DeployTool;component/Styles/Colors.Dark.xaml");
    private static readonly Uri LightPalette = new("pack://application:,,,/DeployTool;component/Styles/Colors.Light.xaml");

    public static bool IsLight { get; private set; }

    public static event EventHandler? Changed;

    /// <summary>Applies the saved choice; call once at startup, before the first window is shown.</summary>
    public static void Initialize()
    {
        IsLight = ReadSavedIsLight();
        if (IsLight) ApplyPalette();
    }

    public static void Toggle()
    {
        IsLight = !IsLight;
        ApplyPalette();
        Save();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static void ApplyPalette()
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var palette = new ResourceDictionary { Source = IsLight ? LightPalette : DarkPalette };
        if (dictionaries.Count > 0)
            dictionaries[0] = palette;
        else
            dictionaries.Add(palette);
    }

    private static bool ReadSavedIsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
            return string.Equals(key?.GetValue(RegistryValue) as string, "Light", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false; // purely cosmetic: fall back to dark
        }
    }

    private static void Save()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
            key?.SetValue(RegistryValue, IsLight ? "Light" : "Dark");
        }
        catch
        {
            // Not being able to remember the choice must never break the app.
        }
    }
}
