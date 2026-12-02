using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using DeployTool.ViewModels;

namespace DeployTool;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _copiedTimer = new() { Interval = TimeSpan.FromSeconds(1.8) };

    public MainWindow(string shareRoot)
    {
        InitializeComponent();
        _viewModel = new MainViewModel(shareRoot);
        DataContext = _viewModel;
        _viewModel.LogLines.CollectionChanged += LogLines_CollectionChanged;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
        StateChanged += (_, _) => UpdateWindowStateVisuals();
        _copiedTimer.Tick += (_, _) => ShowCopied(false);
        UpdateThemeButton();
    }

    // ===== Live log =====

    private void LogLines_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            LogTextBox.Clear();
            return;
        }
        if (e.NewItems is null) return;

        // Follow new lines only while the view is at the bottom and nothing is selected, so
        // scrolling back or selecting lines to copy isn't undone by the next log line.
        var follow = LogTextBox.SelectionLength == 0
                     && LogTextBox.VerticalOffset + LogTextBox.ViewportHeight >= LogTextBox.ExtentHeight - 4;
        foreach (string line in e.NewItems)
        {
            if (LogTextBox.Text.Length > 0) LogTextBox.AppendText(Environment.NewLine);
            LogTextBox.AppendText(line);
        }
        if (follow) LogTextBox.ScrollToEnd();
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(LogTextBox.Text);
            ShowCopied(true);
        }
        catch (COMException)
        {
            // Another program holds the clipboard; the user can simply click again.
        }
    }

    private void ShowCopied(bool copied)
    {
        _copiedTimer.Stop();
        CopyLogIcon.Text = copied ? "" : ""; // CheckMark / Copy
        CopyLogLabel.Text = copied ? "Gekopieerd" : "Alles kopiëren";
        if (copied) _copiedTimer.Start();
    }

    // ===== Theme: click the logo =====

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.Toggle();
        UpdateThemeButton();
    }

    private void UpdateThemeButton()
    {
        var label = ThemeManager.IsLight ? "Donkere modus aanzetten" : "Lichte modus aanzetten";
        ThemeButton.ToolTip = label;
        AutomationProperties.SetName(ThemeButton, label);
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
        AutomationProperties.SetName(MaxButton, (string)MaxButton.ToolTip);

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
