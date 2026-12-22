using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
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
    private readonly ElementHost _host = new() { Dock = Forms.DockStyle.Fill };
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
        _host.Child = View;
        Controls.Add(_host);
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
        RefreshShelf();
        FocusManager.SetFocusedElement(View, View.Add);
        Show();
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213);
        var source = (HwndSource)PresentationSource.FromVisual(View);
        _nativeDrop = new FileShelfNativeDropTarget([Handle, _host.Handle, source.Handle],
            (_, id) => !_closed && !Widget.FileShelfBusy && !_outgoingDrag && _interactionDepth == 0 &&
                       !string.Equals(id, Widget.Id.ToString("D"), StringComparison.OrdinalIgnoreCase),
            NativeDropHover, NativeDropFiles);
        _timer.Start();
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
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private void BuildContent()
    {
        using var stream = typeof(FileShelfWindow).Assembly.GetManifestResourceStream("CrabDesk.Runtime.Assets.WidgetIcons.file-shelf.png");
        if (stream is not null)
            View.Resources["ShelfIcon"] = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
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
            View.Tab.ToolTip = Widget.DisplayTitle;
            View.Count.Text = $"{Widget.FileShelfItems.Count} 个文件 · 全局悬浮";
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
        View.Resources["Surface"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(37, 40, 45) : Media.Color.FromRgb(250, 250, 252));
        View.Resources["Ink"] = ControlCenterPopup.SurfaceInk(dark, 245);
        View.Resources["Stroke"] = ControlCenterPopup.SurfaceInk(dark, 38);
        View.Resources["Subtle"] = ControlCenterPopup.SurfaceInk(dark, 14);
        View.Resources["Hover"] = ControlCenterPopup.SurfaceInk(dark, 35);
        View.Resources["Selection"] = new Media.SolidColorBrush(dark ? Media.Color.FromRgb(52, 81, 106) : Media.Color.FromRgb(211, 232, 253));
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
}
