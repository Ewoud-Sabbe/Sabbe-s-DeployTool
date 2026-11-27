using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DeployTool.ViewModels;

namespace DeployTool;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(string shareRoot)
    {
        InitializeComponent();
        _viewModel = new MainViewModel(shareRoot);
        DataContext = _viewModel;
        _viewModel.LogLines.CollectionChanged += LogLines_CollectionChanged;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
        StateChanged += (_, _) => UpdateWindowStateVisuals();
    }

    private bool _scrollQueued;

    private void LogLines_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Scroll later, not inside this event: this handler can run before the ListBox itself has
        // processed the new line, and scrolling it then throws "Een ItemsControl is inconsistent
        // met de bron van het bijbehorende item" (crashed sessions at the first setting that took
        // longer than a layout pass). One queued scroll covers a burst of lines.
        if (_scrollQueued) return;
        _scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _scrollQueued = false;
            if (LogListBox.Items.Count > 0)
                LogListBox.ScrollIntoView(LogListBox.Items[^1]);
        }));
    }

    // ===== Custom title bar =====

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Windows 11: keep the rounded corners a normal window gets. Fails harmlessly on Windows 10.
        var hwnd = new WindowInteropHelper(this).Handle;
        var preference = DwmWindowCornerPreferenceRound;
        _ = DwmSetWindowAttribute(hwnd, DwmWindowAttributeWindowCornerPreference, ref preference, sizeof(int));
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void UpdateWindowStateVisuals()
    {
        var maximized = WindowState == WindowState.Maximized;
        MaxButton.Content = maximized ? "" : "";
        MaxButton.ToolTip = maximized ? "Vorig formaat" : "Maximaliseren";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, (string)MaxButton.ToolTip);

        // A maximized window hangs its (now invisible) resize frame off the screen edges;
        // without this inset the header and caption buttons would be cut off.
        RootGrid.Margin = maximized ? GetMaximizedFrameInset() : new Thickness(0);
    }

    private Thickness GetMaximizedFrameInset()
    {
        var x = GetSystemMetrics(SmCxSizeFrame) + GetSystemMetrics(SmCxPaddedBorder);
        var y = GetSystemMetrics(SmCySizeFrame) + GetSystemMetrics(SmCxPaddedBorder);
        var toDip = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
        var scaleX = toDip?.M11 ?? 1.0;
        var scaleY = toDip?.M22 ?? 1.0;
        return new Thickness(x * scaleX, y * scaleY, x * scaleX, y * scaleY);
    }

    private const int SmCxSizeFrame = 32;
    private const int SmCySizeFrame = 33;
    private const int SmCxPaddedBorder = 92;
    private const int DwmWindowAttributeWindowCornerPreference = 33;
    private const int DwmWindowCornerPreferenceRound = 2;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
