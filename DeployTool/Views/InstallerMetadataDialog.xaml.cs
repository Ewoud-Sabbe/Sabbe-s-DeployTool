using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DeployTool.ViewModels;

namespace DeployTool.Views;

public partial class InstallerMetadataDialog : Window
{
    public InstallerMetadataDialogViewModel ViewModel { get; }

    public InstallerMetadataDialog(InstallerMetadataDialogViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // This dialog keeps the standard Windows title bar; draw it dark or light to match the app.
        // Attribute 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1+); fails harmlessly before that.
        var enabled = ThemeManager.IsLight ? 0 : 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref enabled, sizeof(int));
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
