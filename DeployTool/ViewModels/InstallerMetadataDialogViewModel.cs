using CommunityToolkit.Mvvm.ComponentModel;
using DeployTool.Core.Models;

namespace DeployTool.ViewModels;

public partial class InstallerMetadataDialogViewModel : ObservableObject
{
    public string FileName { get; }

    public string TimeoutHint => $"leeg = standaard ({InstallerCatalogEntry.DefaultTimeoutMinutes} min). Daarna wordt de installer gestopt.";

    [ObservableProperty]
    private string displayName;

    [ObservableProperty]
    private string silentArgs = string.Empty;

    [ObservableProperty]
    private string category = string.Empty;

    [ObservableProperty]
    private bool defaultSelected;

    /// <summary>Free text so an empty box means "default"; non-numeric input falls back to the default.</summary>
    [ObservableProperty]
    private string timeoutMinutes = string.Empty;

    [ObservableProperty]
    private string extraSuccessExitCodes = string.Empty;

    public InstallerMetadataDialogViewModel(string fileName)
    {
        FileName = fileName;
        displayName = fileName;
    }

    public InstallerDefinition ToDefinition() => new()
    {
        FileName = FileName,
        DisplayName = DisplayName.Trim() is { Length: > 0 } n ? n : FileName,
        SilentArgs = SilentArgs.Trim(),
        Category = Category.Trim(),
        DefaultSelected = DefaultSelected,
        TimeoutMinutes = int.TryParse(TimeoutMinutes.Trim(), out var minutes) && minutes > 0 ? minutes : 0,
        // Normalized to "1, 2" so the JSON stays readable and junk input is dropped.
        ExtraSuccessExitCodes = string.Join(", ", InstallerCatalogEntry.ParseExitCodes(ExtraSuccessExitCodes)),
    };
}
