using System.Drawing;
using CrabDesk.Core;
using Forms = System.Windows.Forms;
using Media = System.Windows.Media;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace CrabDesk.Runtime;

/// <summary>Shared native hosting for weather details and location management.</summary>
internal abstract class WeatherPopup : ControlCenterPopup
{
    protected readonly CrabDeskRuntime Runtime;
    protected readonly DesktopWidget Widget;
    protected readonly MonitorLayout Monitor;
    protected bool Dark { get; private set; }
    private readonly int _width, _height;
    private Rectangle _area;
    private bool _fromCenter;
    private double _scale;
    private (Size Size, int Radius)? _lastShape;
    private (string Background, string Accent, double Radius)? _palette;
    protected override bool CanDismissOnDeactivate => false;

    // Weather windows follow the box material even when widgets have a separate radius.
    protected override double PopupRadius(GlobalAppearanceSettings settings) =>
        settings.CornerRadius <= 0 ? 0 : OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            ? 8 : Math.Min(20, settings.CornerRadius);

    protected WeatherPopup(CrabDeskRuntime runtime, DesktopWidget widget, MonitorLayout monitor,
        string title, int width, int height)
        : base(title, false, Color.SteelBlue, monitor.DpiScale, width, height, detailCard: true,
            animationsEnabled: runtime.State.Settings.Appearance.AnimationEnabled, liveColors: true)
    {
        Runtime = runtime;
        Widget = widget;
        Monitor = monitor;
        _width = width;
        _height = height;
        _scale = monitor.DpiScale;
        _area = new((int)monitor.PixelWorkArea.X, (int)monitor.PixelWorkArea.Y,
            (int)monitor.PixelWorkArea.Width, (int)monitor.PixelWorkArea.Height);
        Text = title + " - CrabDesk";
    }

    internal void Present(Forms.Form? owner)
    {
        try
        {
            _fromCenter = owner is WidgetCenterForm;
            if (owner is not null) _area = Forms.Screen.FromControl(owner).WorkingArea;
            Bounds = Place(_area, GetAnchorBounds(owner), PixelSize(_height));
            _ = Handle;
            _scale = Media.VisualTreeHelper.GetDpi(ContentView).DpiScaleX;
            Bounds = Place(_area, GetAnchorBounds(owner), PixelSize(_height));
            Render();
            Runtime.Changed += RuntimeChanged;
            if (owner is null) Show();
            else Show(owner);
            Activate();
            FocusInitialControl();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private Rectangle GetAnchorBounds(Forms.Form? owner)
    {
        if (owner is not null) return owner.Bounds;
        var bounds = Widget.Bounds;
        return new((int)(Monitor.PixelBounds.X + bounds.X * _scale), (int)(Monitor.PixelBounds.Y + bounds.Y * _scale),
            (int)(bounds.Width * _scale), (int)(bounds.Height * _scale));
    }

    private Size PixelSize(double height) => new((int)Math.Round(_width * _scale), (int)Math.Ceiling(height * _scale));

    internal static Rectangle Place(Rectangle area, Rectangle anchor, Size desired)
    {
        var width = Math.Clamp(desired.Width, 1, Math.Max(1, area.Width - 24));
        var height = Math.Clamp(desired.Height, 1, Math.Max(1, area.Height - 24));
        var x = anchor.Right + 12;
        if (x + width > area.Right) x = anchor.Left - width - 12;
        return new(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(anchor.Top, area.Top, Math.Max(area.Top, area.Bottom - height)), width, height);
    }

    protected void FitContentHeight()
    {
        ContentView.Measure(new Wpf.Size(Width / _scale, double.PositiveInfinity));
        var height = Math.Clamp(PixelSize(ContentView.DesiredSize.Height).Height, 1, Math.Max(1, _area.Height - 24));
        if (height != Height)
        {
            Bounds = new(Left, Math.Clamp(Top, _area.Top, Math.Max(_area.Top, _area.Bottom - height)), Width, height);
            UpdateLegacyCorners();
        }
    }

    private void RuntimeChanged(object? sender, EventArgs args)
    {
        if (IsClosing || IsDisposed) return;
        if (Runtime.IsPaused || !Runtime.State.Widgets.Contains(Widget) ||
            _fromCenter && (!Runtime.IsWidgetCenterVisible || Widget.Placement != WidgetPlacement.Center))
        {
            Dismiss();
            return;
        }
        Render();
    }

    private void Render()
    {
        var appearance = Runtime.State.Boxes.FirstOrDefault()?.Appearance ?? Runtime.State.Settings.DefaultBoxAppearance;
        var settings = Runtime.State.Settings.Appearance;
        ApplyPopupMaterial(appearance, settings);
        var palette = (appearance.Background, appearance.Accent, settings.CornerRadius);
        var changed = _palette != palette;
        if (changed)
        {
            _palette = palette;
            Dark = BackColor.R * .299 + BackColor.G * .587 + BackColor.B * .114 < 150;
            SetInk(ForegroundInk, Dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(31, 35, 41));
            SetInk(SecondaryInk, Dark ? Color.FromArgb(190, 198, 210) : Color.FromArgb(82, 90, 103));
            SetInk(AccentInk, BoxBorderStyle.TryParseColor(appearance.Accent, out var accent) ? accent : Color.SteelBlue);
            var ink = Dark ? Color.White : Color.FromArgb(31, 35, 41);
            SetInk(RowInk, Color.FromArgb(12, ink));
            SetInk(HoverInk, Color.FromArgb(24, ink));
            SetInk(TrackInk, Color.FromArgb(44, ink));
            ContentView.Resources["MixerAccent"] = AccentInk.Clone();
            ContentView.Resources["MixerTrack"] = TrackInk.Clone();
            ContentView.Resources["MixerHover"] = HoverInk.Clone();
            ContentView.Resources["MixerScrollThumb"] = SurfaceInk(Dark, 74);
        }
        UpdateWeather(changed);
        UpdateLegacyCorners();
    }

    private void UpdateLegacyCorners()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        var radius = Math.Min(Math.Min(Width, Height) / 2, (int)Math.Round(PopupRadius(Runtime.State.Settings.Appearance) * _scale));
        if (_lastShape == (Size, radius)) return;
        _lastShape = (Size, radius);
        if (radius <= 0) { Region = null; return; }
        var d = radius * 2;
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(Width - d, 0, d, d, 270, 90);
        path.AddArc(Width - d, Height - d, d, d, 0, 90);
        path.AddArc(0, Height - d, d, d, 90, 90);
        path.CloseFigure();
        Region = new Region(path);
    }

    private static void SetInk(Media.Brush ink, Color color) =>
        ((Media.SolidColorBrush)ink).Color = Media.Color.FromArgb(color.A, color.R, color.G, color.B);

    protected WpfControls.TextBlock Label(string text, double size = 12, bool bold = false)
    {
        var label = TextLabel(text, size, bold);
        label.Foreground = bold || size >= 18 ? ForegroundInk : SecondaryInk;
        label.TextWrapping = Wpf.TextWrapping.Wrap;
        return label;
    }

    protected abstract void UpdateWeather(bool paletteChanged);
    protected abstract void FocusInitialControl();

    protected override void Dispose(bool disposing)
    {
        if (disposing) Runtime.Changed -= RuntimeChanged;
        base.Dispose(disposing);
    }
}
