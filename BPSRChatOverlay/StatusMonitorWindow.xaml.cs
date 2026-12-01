using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using BPSRChatOverlay.Config;
using BPSRChatOverlay.Managers;
using BPSRChatOverlay.Models;
using Microsoft.Win32;
using Serilog;
using Screen = System.Windows.Forms.Screen;

namespace BPSRChatOverlay;

public partial class StatusMonitorWindow : Window
{
    private const double RowHeight = 22;
    private const double LabelWidth = 78;
    private const double ValueWidth = 96;
    private const double ColumnGap = 24;
    private const int WmNcHitTest = 0x0084;
    private const int WmSizing = 0x0214;
    private const int WmEnterSizeMove = 0x0231;
    private const int WmExitSizeMove = 0x0232;
    private const uint MoveOnlyFlags = 0x0015; // NOSIZE | NOZORDER | NOACTIVATE

    private readonly StatusMonitorCapture _capture;
    private readonly DispatcherTimer _refreshTimer;
    private readonly List<SlotDisplay> _displays = [];
    private HwndSource? _source;
    private IntPtr _handle;
    private bool _clickThrough;
    private bool _highlightChanges;
    private bool _inSizeMove;
    private double _baseWidth;
    private double _baseHeight;
    private double _preferredScale;
    private double _effectiveScale;
    private long? _generation;

    internal event Action<int, int, double>? PlacementChanged;

    internal StatusMonitorWindow(StatusMonitorCapture capture)
    {
        InitializeComponent();
        _capture = capture;
        _refreshTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _refreshTimer.Tick += RefreshValues;
    }

    internal void ApplySettings(StatusMonitorSettings settings, bool topmost, bool clickThrough,
        bool resetPosition = false)
    {
        _highlightChanges = settings.HighlightChanges;
        _preferredScale = settings.Scale;

        Color background = ParseColor(settings.BackgroundColor);
        background.A = (byte)Math.Round(settings.BackgroundOpacity * byte.MaxValue);
        Surface.Background = new SolidColorBrush(background);
        ApplyWindowBehavior(topmost, clickThrough);
        BuildSlots(settings);
        RefreshValues(this, EventArgs.Empty);

        if (_handle == IntPtr.Zero)
        {
            ApplyScale(_preferredScale, sizeWindow: true);
            if (settings.LeftPixels is int left && settings.TopPixels is int top)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Loaded += RestorePosition;

                void RestorePosition(object sender, RoutedEventArgs e)
                {
                    Loaded -= RestorePosition;
                    QueuePlacementCheck(save: false, (left, top));
                }
            }
        }
        else if (settings.LeftPixels is int left && settings.TopPixels is int top)
        {
            FitAndPosition(left, top);
        }
        else if (GetWindowRect(_handle, out var bounds))
        {
            FitAndPosition(bounds.Left, bounds.Top, center: resetPosition);
        }
    }

    internal void ApplyWindowBehavior(bool topmost, bool clickThrough)
    {
        Topmost = topmost;
        _clickThrough = clickThrough;
        // Layered windows need a nonzero pixel alpha to receive mouse input.
        InputSurface.Background = !clickThrough && Surface.Background is SolidColorBrush { Color.A: 0 }
            ? new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
            : null;
        if (_handle != IntPtr.Zero)
        {
            MainWindow.SetClickThroughStyle(_handle, clickThrough);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WindowMessageHook);
        MainWindow.SetClickThroughStyle(_handle, _clickThrough);
        DpiChanged += (_, _) => QueuePlacementCheck(save: false);
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        _refreshTimer.Start();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        QueuePlacementCheck(save: false);
    }

    protected override void OnClosed(EventArgs e)
    {
        _refreshTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        _source?.RemoveHook(WindowMessageHook);
        _handle = IntPtr.Zero;
        base.OnClosed(e);
    }

    private void BuildSlots(StatusMonitorSettings settings)
    {
        _displays.Clear();
        SlotsGrid.Children.Clear();
        SlotsGrid.RowDefinitions.Clear();
        SlotsGrid.ColumnDefinitions.Clear();
        _generation = null;

        int visibleSlots = Array.FindLastIndex(settings.Slots, id => id.HasValue) + 1;
        int rowCount = (visibleSlots + settings.Columns - 1) / settings.Columns;
        int columnCount = Math.Min(visibleSlots, settings.Columns);
        double cellWidth = LabelWidth + ValueWidth;
        for (int column = 0; column < columnCount; column++)
        {
            double width = cellWidth + (column == 0 ? 0 : ColumnGap);
            SlotsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        }

        for (int row = 0; row < rowCount; row++)
        {
            SlotsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
        }

        var labelBrush = new SolidColorBrush(ParseColor(settings.LabelColor));
        var valueBrush = new SolidColorBrush(ParseColor(settings.ValueColor));
        var highlightBrush = new SolidColorBrush(ParseColor(settings.HighlightColor));
        DropShadowEffect? shadow = settings.TextShadow
            ? new DropShadowEffect { Color = Colors.Black, ShadowDepth = 1, BlurRadius = 3, Opacity = 0.9 }
            : null;
        shadow?.Freeze();

        for (int index = 0; index < visibleSlots; index++)
        {
            if (settings.Slots[index] is not int attrId)
            {
                continue;
            }

            int column = index % settings.Columns;
            var item = StatusMonitorItem.Items.First(candidate => (int)candidate.Attribute == attrId);
            var cell = new Grid { Margin = new Thickness(column == 0 ? 0 : ColumnGap, 0, 0, 0) };
            var highlight = new Border { Background = highlightBrush, Opacity = 0, IsHitTestVisible = false };
            cell.Children.Add(highlight);
            var label = new TextBlock
            {
                Text = item.Label,
                FontSize = 11,
                Foreground = labelBrush,
                Effect = shadow
            };
            var value = new TextBlock
            {
                TextAlignment = TextAlignment.Right,
                FontFamily = new FontFamily("Consolas"),
                Foreground = valueBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = shadow
            };
            var valueRun = new Run();
            value.Inlines.Add(valueRun);
            if (item.IsPercentage)
            {
                // Consolas gives thin-space characters the same width as a regular space.
                value.Inlines.Add(new Run(" ") { FontSize = 5 });
                value.Inlines.Add(new Run("%"));
            }

            // Keep the fixed column width even for values longer than the normal display range.
            var valueBox = new Viewbox
            {
                Child = value,
                Stretch = Stretch.Fill,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            cell.Children.Add(new BaselineRow(label, value, valueBox));
            Grid.SetRow(cell, index / settings.Columns);
            Grid.SetColumn(cell, column);
            SlotsGrid.Children.Add(cell);
            var display = new SlotDisplay(item, valueRun, highlight);
            display.SetValueText(null);
            _displays.Add(display);
        }

        _baseWidth = cellWidth * columnCount + ColumnGap * Math.Max(0, columnCount - 1)
            + Surface.Padding.Left + Surface.Padding.Right;
        _baseHeight = RowHeight * rowCount + Surface.Padding.Top + Surface.Padding.Bottom;
    }

    private void RefreshValues(object? sender, EventArgs e)
    {
        try
        {
            var snapshot = _capture.GetSnapshot();
            bool reset = _generation != snapshot.Generation;
            _generation = snapshot.Generation;
            foreach (var display in _displays)
            {
                long? value = snapshot.GetValue(display.Item.Attribute);
                if (reset)
                {
                    display.Highlight.BeginAnimation(OpacityProperty, null);
                }

                if (value == display.LastValue)
                {
                    continue;
                }

                if (_highlightChanges && !reset && display.LastValue.HasValue && value.HasValue)
                {
                    var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(500))));
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1000))));
                    display.Highlight.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
                }

                display.LastValue = value;
                display.SetValueText(value);
            }
        }
        catch (Exception ex)
        {
            _refreshTimer.Stop();
            Log.Warning(ex, "Status monitor display refresh failed");
        }
    }

    private void Surface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        e.Handled = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // WPF can reject the drag if the button was released in the meantime.
        }
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmEnterSizeMove)
        {
            _inSizeMove = true;
        }
        else if (message == WmExitSizeMove)
        {
            _inSizeMove = false;
            QueuePlacementCheck(save: true);
        }

        if (_clickThrough)
        {
            return IntPtr.Zero;
        }

        switch (message)
        {
            case WmNcHitTest when GetWindowRect(hwnd, out var bounds):
                int hit = GetResizeHit(lParam, bounds);
                handled = hit != 0;
                return new IntPtr(hit);
            case WmSizing:
                try
                {
                    ResizeProportionally(wParam.ToInt32(), lParam);
                    handled = true;
                    return new IntPtr(1);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to resize status monitor");
                }
                break;
        }

        return IntPtr.Zero;
    }

    private int GetResizeHit(IntPtr position, NativeRect rect)
    {
        long packed = position.ToInt64();
        int x = unchecked((short)packed);
        int y = unchecked((short)(packed >> 16));
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int marginX = (int)Math.Ceiling(5 * dpi.DpiScaleX);
        int marginY = (int)Math.Ceiling(5 * dpi.DpiScaleY);
        bool left = x < rect.Left + marginX;
        bool right = x >= rect.Right - marginX;
        bool top = y < rect.Top + marginY;
        bool bottom = y >= rect.Bottom - marginY;
        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => 13,
            (_, true, true, _) => 14,
            (true, _, _, true) => 16,
            (_, true, _, true) => 17,
            (true, _, _, _) => 10,
            (_, true, _, _) => 11,
            (_, _, true, _) => 12,
            (_, _, _, true) => 15,
            _ => 0
        };
    }

    private void ResizeProportionally(int edge, IntPtr sizingRect)
    {
        var rect = Marshal.PtrToStructure<NativeRect>(sizingRect);
        var screen = Screen.FromRectangle(ToScreenRectangle(rect));
        MainWindow.GetMonitorDpi(screen.WorkingArea, out uint dpiX, out uint dpiY);
        double baseWidthPx = _baseWidth * dpiX / 96;
        double baseHeightPx = _baseHeight * dpiY / 96;
        double scaleX = ((double)rect.Right - rect.Left) / baseWidthPx;
        double scaleY = ((double)rect.Bottom - rect.Top) / baseHeightPx;
        double proposed = edge switch
        {
            1 or 2 => scaleX,
            3 or 6 => scaleY,
            _ => Math.Abs(scaleX - _effectiveScale) >= Math.Abs(scaleY - _effectiveScale)
                ? scaleX : scaleY
        };
        double maxScale = Math.Min(StatusMonitorSettings.MaxScale,
            Math.Min(screen.WorkingArea.Width / baseWidthPx, screen.WorkingArea.Height / baseHeightPx));
        _preferredScale = Math.Clamp(proposed, Math.Min(StatusMonitorSettings.MinScale, maxScale), maxScale);
        int width = Math.Max(1, (int)Math.Round(baseWidthPx * _preferredScale));
        int height = Math.Max(1, (int)Math.Round(baseHeightPx * _preferredScale));
        if (edge is 1 or 4 or 7)
            rect.Left = rect.Right - width;
        else
            rect.Right = rect.Left + width;
        if (edge is 3 or 4 or 5)
            rect.Top = rect.Bottom - height;
        else
            rect.Bottom = rect.Top + height;

        ApplyScale(_preferredScale, sizeWindow: false);
        Marshal.StructureToPtr(rect, sizingRect, false);
    }

    private void ApplyScale(double scale, bool sizeWindow)
    {
        _effectiveScale = scale;
        ContentScale.ScaleX = ContentScale.ScaleY = scale;
        if (sizeWindow)
        {
            Width = _baseWidth * scale;
            Height = _baseHeight * scale;
        }
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e) => QueuePlacementCheck(save: false);

    private void QueuePlacementCheck(bool save, (int Left, int Top)? restore = null)
    {
        if (Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            try
            {
                if (_handle == IntPtr.Zero || _inSizeMove || !GetWindowRect(_handle, out var bounds))
                {
                    return;
                }

                var position = restore is { } saved
                    ? FitAndPosition(saved.Left, saved.Top)
                    : FitAndPosition(bounds.Left, bounds.Top, Screen.FromRectangle(ToScreenRectangle(bounds)));
                if (save)
                {
                    PlacementChanged?.Invoke(position.Left, position.Top, _preferredScale);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to restore or save status monitor placement");
            }
        }));
    }

    private (int Left, int Top) FitAndPosition(int left, int top, Screen? screen = null, bool center = false)
    {
        var area = (screen ?? Screen.FromPoint(new System.Drawing.Point(left, top))).WorkingArea;
        MainWindow.GetMonitorDpi(area, out uint dpiX, out uint dpiY);
        double baseWidthPx = _baseWidth * dpiX / 96;
        double baseHeightPx = _baseHeight * dpiY / 96;
        double fitScale = Math.Min(area.Width / baseWidthPx, area.Height / baseHeightPx);
        double scale = Math.Min(_preferredScale, fitScale);
        ApplyScale(scale, sizeWindow: true);

        int width = Math.Max(1, (int)Math.Ceiling(baseWidthPx * scale));
        int height = Math.Max(1, (int)Math.Ceiling(baseHeightPx * scale));
        int x = center ? area.Left + (area.Width - width) / 2
            : Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width));
        int y = center ? area.Top + (area.Height - height) / 2
            : Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - height));
        if (!GetWindowRect(_handle, out var bounds) || bounds.Left != x || bounds.Top != y)
        {
            if (!SetWindowPos(_handle, IntPtr.Zero, x, y, 0, 0, MoveOnlyFlags))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        return (x, y);
    }

    private static System.Drawing.Rectangle ToScreenRectangle(NativeRect rect) =>
        System.Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

    private static Color ParseColor(string value) => (Color)ColorConverter.ConvertFromString(value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y,
        int width, int height, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private sealed class BaselineRow : Panel
    {
        private readonly TextBlock _label;
        private readonly TextBlock _value;
        private readonly Viewbox _valueBox;

        public BaselineRow(TextBlock label, TextBlock value, Viewbox valueBox)
        {
            _label = label;
            _value = value;
            _valueBox = valueBox;
            Children.Add(label);
            Children.Add(valueBox);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            _label.Measure(new Size(LabelWidth, RowHeight));
            _valueBox.Measure(new Size(ValueWidth, RowHeight));
            return new Size(LabelWidth + ValueWidth, RowHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double labelHeight = _label.DesiredSize.Height;
            double valueHeight = _valueBox.DesiredSize.Height;
            double labelBaseline = _label.BaselineOffset;
            // Include the Viewbox's vertical scale when it has to fit a tall glyph.
            double valueBaseline = _value.BaselineOffset * valueHeight / _value.DesiredSize.Height;
            double ascent = Math.Max(labelBaseline, valueBaseline);
            double descent = Math.Max(labelHeight - labelBaseline, valueHeight - valueBaseline);
            double baseline = (finalSize.Height - ascent - descent) / 2 + ascent;

            _label.Arrange(new Rect(0, baseline - labelBaseline, LabelWidth, labelHeight));
            _valueBox.Arrange(new Rect(LabelWidth, baseline - valueBaseline, ValueWidth, valueHeight));
            return finalSize;
        }
    }

    private sealed class SlotDisplay(StatusMonitorItem item, Run valueText, Border highlight)
    {
        public StatusMonitorItem Item { get; } = item;
        public Border Highlight { get; } = highlight;
        public long? LastValue { get; set; }

        public void SetValueText(long? value)
        {
            string formatted = Item.FormatValue(value);
            valueText.Text = Item.IsPercentage ? formatted[..^1] : formatted;
        }
    }
}
