using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeployTool.Behaviors;

/// <summary>
/// Frosted-glass background for a Border: it shows the part of the window's blurred backdrop
/// (window colour + blurred S logo + glass tint, the element named <see cref="HostName"/>) that
/// lies right behind it. WPF has no backdrop blur, so the Border's Background becomes a
/// VisualBrush of that host, cut to the Border's own position and kept in sync with the layout.
/// </summary>
public static class Backdrop
{
    public const string HostName = "BackdropHost";

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(Backdrop), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(BackdropState), typeof(Backdrop));

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border) return;

        if (e.NewValue is true)
        {
            var state = new BackdropState(border);
            border.SetValue(StateProperty, state);
            border.Loaded += state.OnLoaded;
            border.Unloaded += state.OnUnloaded;
            if (border.IsLoaded) state.OnLoaded(border, new RoutedEventArgs());
        }
        else if (border.GetValue(StateProperty) is BackdropState state)
        {
            state.OnUnloaded(border, new RoutedEventArgs());
            border.Loaded -= state.OnLoaded;
            border.Unloaded -= state.OnUnloaded;
            border.ClearValue(StateProperty);
            border.ClearValue(Border.BackgroundProperty);
        }
    }

    private sealed class BackdropState(Border border)
    {
        private FrameworkElement? _host;
        private VisualBrush? _brush;

        public void OnLoaded(object sender, RoutedEventArgs e)
        {
            _host ??= Window.GetWindow(border)?.FindName(HostName) as FrameworkElement;
            if (_host is null) return;

            if (_brush is null)
            {
                _brush = new VisualBrush(_host)
                {
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Stretch = Stretch.Fill,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                };
                RenderOptions.SetCachingHint(_brush, CachingHint.Cache);
            }
            border.Background = _brush;
            border.LayoutUpdated -= OnLayoutUpdated;
            border.LayoutUpdated += OnLayoutUpdated;
            OnLayoutUpdated(border, EventArgs.Empty);
        }

        public void OnUnloaded(object sender, RoutedEventArgs e) => border.LayoutUpdated -= OnLayoutUpdated;

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            if (_host is null || _brush is null || !border.IsVisible || border.ActualWidth <= 0) return;
            try
            {
                var topLeft = border.TransformToVisual(_host).Transform(new Point(0, 0));
                var rect = new Rect(topLeft, new Size(border.ActualWidth, border.ActualHeight));
                if (_brush.Viewbox != rect) _brush.Viewbox = rect;
            }
            catch (InvalidOperationException)
            {
                // Not in the same visual tree (yet); the next layout pass tries again.
            }
        }
    }
}
