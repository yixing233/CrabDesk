using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using CrabDesk.Core;
using CrabDesk.Native;
using Forms = System.Windows.Forms;
using Media = System.Windows.Media;
using Wpf = System.Windows.Controls;

namespace CrabDesk.Runtime;

internal partial class FileShelfView : Wpf.Grid
{
    internal FileShelfView() => InitializeComponent();
}

internal sealed partial class FileShelfWindow : Forms.Form
{
    private readonly CrabDeskRuntime _runtime;
    public DesktopWidget Widget { get; }
    private IntPtr _hwnd => Handle;
    internal FileShelfView View { get; } = new();
    private HwndSource? _source;
    private Forms.IMessageFilter? _keyboard;
    private readonly Media.SolidColorBrush _shellBackground = new();
    private readonly Forms.Timer _timer = new() { Interval = 100 };
    private readonly ObservableCollection<FileShelfRow> _rows = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _iconGate = new(4);
    private FileShelfNativeDropTarget? _nativeDrop;
    internal FileShelfNativeDropTarget.IDropTarget DropTarget => _nativeDrop!.Target;
    private bool _updating, _closed, _collapsed, _outgoingDrag, _incomingDrag, _menuOpen;
    private bool? _dark;
    private int _interactionDepth;
    private long _outsideSince, _insideSince, _lastAvailability;
    private LayoutRect _expanded;
    private FileShelfDockEdge _edge;
    private LayoutRect? _lastSavedBounds;
    private string? _lastMonitorId;
    internal bool IsCollapsed => _collapsed;

    public FileShelfWindow(CrabDeskRuntime runtime, DesktopWidget widget)
    {
        _runtime = runtime;
        Widget = widget;
        Text = "文件中转站 - CrabDesk";
        FormBorderStyle = Forms.FormBorderStyle.None;
        AutoScaleMode = Forms.AutoScaleMode.None;
        StartPosition = Forms.FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        // DWM treats the black backing of the extended frame as transparent.
        BackColor = System.Drawing.Color.Black;
        View.Shell.Background = _shellBackground;
        _timer.Tick += Tick;
        BuildContent();
    }

    protected override bool ShowWithoutActivation => true;
    protected override Forms.CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle = (parameters.ExStyle | 0x80) & ~0x40000; // TOOLWINDOW, no APPWINDOW
            return parameters;
        }
    }

    internal void Present()
    {
        DesktopPopupWindow.Track(Handle);
        var margins = new FrameMargins(-1, -1, -1, -1);
        DwmExtendFrameIntoClientArea(Handle, ref margins);
        _source = new HwndSource(new HwndSourceParameters(Text, ClientSize.Width, ClientSize.Height)
        {
            ParentWindow = Handle,
            WindowStyle = 0x50000000, // WS_CHILD | WS_VISIBLE
            UsesPerPixelTransparency = true,
            TreatAsInputRoot = true
        });
        _source.CompositionTarget.BackgroundColor = Media.Colors.Transparent;
        _source.RootVisual = View;
        _keyboard = new DesktopWidgetInputForm.PopupKeyboardFilter(_source);
        Forms.Application.AddMessageFilter(_keyboard);
        RefreshShelf();
        FocusManager.SetFocusedElement(View, View.Add);
        Show();
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213);
        _nativeDrop = new FileShelfNativeDropTarget([Handle, _source.Handle],
            (_, id) => !_closed && !Widget.FileShelfBusy && !_outgoingDrag && _interactionDepth == 0 &&
                       !string.Equals(id, Widget.Id.ToString("D"), StringComparison.OrdinalIgnoreCase),
            NativeDropHover, NativeDropFiles);
        _timer.Start();
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        if (_source is { } source)
            SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, ClientSize.Width, ClientSize.Height, 0x0014);
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (_source is { } source)
            SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0015);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            _timer.Dispose();
            StopMotion();
            _nativeDrop?.Dispose();
            if (View.Files.ContextMenu is { } menu) menu.IsOpen = false;
            if (_keyboard != null) Forms.Application.RemoveMessageFilter(_keyboard);
            _source?.Dispose();
            _source = null;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private void BuildContent()
    {
        var icons = TablerRuntimeIcons.CreateWpfFontFamily();
        View.Resources["Icons"] = icons;
        View.Resources["FileGlyph"] = TablerRuntimeIcons.GetGlyph(TablerRuntimeIcon.File);
        Wpf.TextBlock.SetFontFamily(View, new Media.FontFamily(BoxAppearance.DefaultFontFamily));
        View.Pin.FontFamily = View.CloseButton.FontFamily = icons;
        View.Pin.FontSize = View.CloseButton.FontSize = 16;
        View.Pin.Content = TablerRuntimeIcons.GetGlyph(TablerRuntimeIcon.Pin);
        View.CloseButton.Content = TablerRuntimeIcons.GetGlyph(TablerRuntimeIcon.X);
        View.Shell.RenderTransform = _shellOffset;
        View.Panel.RenderTransform = _panelOffset;
        View.Tab.RenderTransform = _tabOffset;
        View.TabIcon.RenderTransform = _tabIconOffset;
        AttachDragHandle(View.DragHandle);
        AttachDragHandle(View.Tab);
        AttachMoveEvents();
        View.Tab.Click += (_, _) => Expand();
        View.Pin.Click += (_, _) => _runtime.SetFileShelfFloating(Widget, true, View.Pin.IsChecked != true);
        View.CloseButton.Click += (_, _) => Close();
        View.Copy.Checked += (_, _) => { if (!_updating) _runtime.SetFileShelfMode(Widget, WidgetFileShelfMode.Copy); };
        View.Reference.Checked += (_, _) => { if (!_updating) _runtime.SetFileShelfMode(Widget, WidgetFileShelfMode.Reference); };
        View.Add.Click += async (_, _) => await PickFilesAsync();
        View.EmptyAdd.Click += async (_, _) => await PickFilesAsync();
        View.Files.ItemsSource = _rows;
        View.Files.SelectionChanged += (_, _) => UpdateStatus();
        AttachFileActions();
        View.PreviewKeyDown += async (_, args) =>
        {
            if (_menuOpen || _interactionDepth > 0) return;
            if (args.Key == Key.Escape && _edge != FileShelfDockEdge.None && Widget.FileShelfFloating.AutoHide)
            {
                args.Handled = true;
                Collapse();
            }
            else if (args.Key == Key.Delete && View.Files.SelectedItems.Count > 0)
            {
                args.Handled = true;
                await RemoveSelectedAsync();
            }
            else if (args.Key == Key.Enter && View.Files.IsKeyboardFocusWithin && View.Files.SelectedItem is FileShelfRow row)
            {
                args.Handled = true;
                await OpenAsync(row.Item, false);
            }
        };
    }

    internal void RefreshShelf()
    {
        if (_closed) return;
        _updating = true;
        try
        {
            View.Heading.Text = Widget.DisplayTitle;
            View.Count.Text = $"{Widget.FileShelfItems.Count} 个文件";
            View.Tab.ToolTip = $"{Widget.DisplayTitle} · {View.Count.Text}";
            View.TabIndicator.Visibility = Widget.FileShelfItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            View.Copy.IsChecked = Widget.FileShelfMode == WidgetFileShelfMode.Copy;
            View.Reference.IsChecked = !View.Copy.IsChecked;
            View.Modes.IsEnabled = View.Add.IsEnabled = View.EmptyAdd.IsEnabled = !Widget.FileShelfBusy;
            var floating = Widget.FileShelfFloating;
            View.Pin.IsChecked = !floating.AutoHide;
            ApplyTheme(_runtime.IsDarkTheme);
            SyncRows();
            UpdateStatus();
            if (_lastSavedBounds != floating.Bounds || _edge != floating.DockEdge || _lastMonitorId != floating.MonitorId)
                RestorePosition();
            if (!floating.AutoHide) Expand();
        }
        finally { _updating = false; }
    }

    private void ApplyTheme(bool dark)
    {
        if (_dark == dark) return;
        _dark = dark;
        _shellBackground.Color = dark ? Media.Color.FromRgb(37, 40, 45) : Media.Color.FromRgb(250, 250, 252);
        View.Resources["Surface"] = new Media.SolidColorBrush(_shellBackground.Color);
        View.Resources["Ink"] = ControlCenterPopup.SurfaceInk(dark, 245);
        View.Resources["Stroke"] = ControlCenterPopup.SurfaceInk(dark, 38);
        View.Resources["Subtle"] = ControlCenterPopup.SurfaceInk(dark, 14);
        View.Resources["Hover"] = ControlCenterPopup.SurfaceInk(dark, 35);
        View.Resources["Selection"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(52, 81, 106) : Media.Color.FromRgb(211, 232, 253));
        View.Resources["AccentInk"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(150, 194, 255) : Media.Color.FromRgb(35, 91, 195));
        View.Resources["Tint"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(45, 59, 82) : Media.Color.FromRgb(227, 238, 255));
        View.Resources["Inset"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(62, 69, 80) : Media.Colors.White);
        View.Resources["GripSurface"] = new Media.SolidColorBrush(dark ? Media.Color.FromArgb(240, 36, 42, 54) : Media.Color.FromArgb(244, 247, 249, 253));
        View.Resources["GripInk"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(173, 193, 226) : Media.Color.FromRgb(106, 127, 162));
    }

    private void UpdateStatus()
    {
        if (_closed) return;
        View.Status.Text = WidgetFileShelfPresentation.Footer(Widget, View.Files.SelectedItems.Count);
        View.Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        View.Files.Visibility = _rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Report(string message)
    {
        if (_closed) return;
        Widget.FileShelfStatus = message; UpdateStatus();
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct FrameMargins(int Left, int Right, int Top, int Bottom);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref FrameMargins margins);
}
