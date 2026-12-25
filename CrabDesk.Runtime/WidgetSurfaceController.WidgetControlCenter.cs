using System.Drawing;
using CrabDesk.Core;
using CrabDesk.Native;
using ToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;

namespace CrabDesk.Runtime;

internal abstract partial class WidgetSurfaceController
{
    // Transient interaction state. Pressed is separate from hovered so a click can
    // darken the control under the pointer while the button is held down, which
    // is the only feedback a card without real widgets can give.
    protected Guid? _controlHoverWidgetId;
    protected ControlCenterPresentation.ControlCenterTarget _controlHoverTarget;
    protected ControlCenterPresentation.ControlCenterTarget _controlPressedTarget;
    protected Guid? _controlPressedWidgetId;
    protected FluentContextMenuStrip? _controlDeviceMenu;
    protected DesktopWidget? _controlDeviceWidget;
    protected ControlCenterPresentation.ControlCenterTarget _controlDeviceTarget;
    protected LayoutRect _controlDeviceBounds;

    /// <summary>Recomputes which control is under the pointer and repaints on change.</summary>
    protected void UpdateControlCenterHover(DesktopWidget? widget, PointF point)
    {
        using var widgetView = EnterWidgetView();
        var target = widget?.Kind == DesktopWidgetKind.ControlCenter
            ? ControlCenterTargetAt(widget, point)
            : ControlCenterPresentation.ControlCenterTarget.None;
        if (_controlHoverWidgetId == widget?.Id && _controlHoverTarget == target) return;
        _controlHoverWidgetId = widget?.Id;
        _controlHoverTarget = target;
        RequestVisualLayerRender();
    }

    /// <summary>Hit target that corresponds to a switch.</summary>
    protected static ControlCenterPresentation.ControlCenterTarget ControlCenterToggleTarget(ControlCenterToggle toggle) => toggle switch
    {
        ControlCenterToggle.WiFi => ControlCenterPresentation.ControlCenterTarget.ToggleWiFi,
        ControlCenterToggle.Bluetooth => ControlCenterPresentation.ControlCenterTarget.ToggleBluetooth,
        _ => ControlCenterPresentation.ControlCenterTarget.ToggleNightLight
    };

    protected bool IsControlHovered(DesktopWidget widget, ControlCenterPresentation.ControlCenterTarget target) =>
        _controlHoverWidgetId == widget.Id && _controlHoverTarget == target;

    protected bool IsControlPressed(DesktopWidget widget, ControlCenterPresentation.ControlCenterTarget target) =>
        _controlPressedWidgetId == widget.Id && _controlPressedTarget == target;

    /// <summary>
    /// Draws the configured quick actions, sliders, device selectors and media strip.
    ///
    /// Every control renders as unavailable when the machine offers no reading,
    /// which is why the snapshot's fields are nullable. A toggle drawn "off" on
    /// a machine that cannot toggle it would send the user clicking a dead
    /// target.
    /// </summary>
    protected void DrawControlCenterWidget(Graphics graphics, DesktopWidget widget, Color text, Color muted, Color accent,
        Color background)
    {
        using var widgetView = EnterWidgetView();
        var body = MonitorBody(widget);
        var snapshot = widget.Controls;
        // A manual foreground choice changes text and controls only.
        var surfaceInk = ResolveAutoTextColor(background);
        var panel = Color.FromArgb(WidgetHasBackground(widget) ? 18 : 0, surfaceInk);

        var actions = ControlQuickActions.For(widget);
        // Keep the whole row on one baseline, including custom actions with
        // longer titles. Narrow tiles stack when any one title doesn't fit.
        Span<float> titleWidths = stackalloc float[actions.Count];
        var tileWidth = ControlCenterPresentation.QuickAction(body, 0, actions.Count).Width;
        var inline = tileWidth >= 76;
        for (var index = 0; inline && index < actions.Count; index++)
        {
            var label = ControlQuickActions.Label(actions[index], snapshot);
            titleWidths[index] = MathF.Ceiling(MeasureWidgetText(graphics, label, 12.5f, true)) + 6;
            inline = titleWidths[index] + 19 + (ControlQuickActions.HasDetails(actions[index]) ? 12 : 0) + 8 <= tileWidth;
        }
        for (var index = 0; index < actions.Count; index++)
        {
            var cell = MonitorRectangle(widget, ControlCenterPresentation.QuickAction(body, index, actions.Count));
            DrawControlCenterQuickAction(graphics, cell, actions[index], snapshot, text, muted, surfaceInk, widget,
                inline ? titleWidths[index] : 0);
        }

        var sliders = MonitorRectangle(widget, ControlCenterPresentation.SliderArea(body));
        var half = (sliders.Width - 14) / 2;
        DrawControlCenterSlider(graphics, new RectangleF(sliders.X, sliders.Y, half, sliders.Height),
            "音量", ControlCenterPresentation.VolumeText(snapshot), snapshot?.VolumePercent, text, muted, ContentTone("content-volume", surfaceInk), labelInset: 26, valueInset: 26);
        DrawControlCenterMuteButton(graphics, widget,
            MonitorRectangle(widget, ControlCenterPresentation.VolumeMuteButton(body)), text, muted, background);
        DrawControlCenterMixerButton(graphics, widget,
            MonitorRectangle(widget, ControlCenterPresentation.VolumeMixerButton(body)), text, background);
        var brightness = _runtime.BrightnessLabels(widget);
        DrawControlCenterSlider(graphics, new RectangleF(sliders.X + half + 14, sliders.Y, half, sliders.Height),
            half >= 150 ? brightness.Slider : "亮度", ControlCenterPresentation.BrightnessText(snapshot), snapshot?.BrightnessPercent, text, muted, ContentTone("content-brightness", surfaceInk), labelInset: 20);
        TablerRuntimeIcons.Draw(graphics, TablerRuntimeIcon.Sun, new(sliders.X + half + 14, sliders.Y, 16, 16),
            snapshot?.BrightnessPercent is null ? Color.FromArgb(100, muted) : text, 16);

        var displayRow = MonitorRectangle(widget, ControlCenterPresentation.BrightnessDisplayRow(body));
        var mediaArea = ControlCenterPresentation.MediaArea(body);
        var outputRow = MonitorRectangle(widget, ControlCenterPresentation.OutputRow(mediaArea));
        var separatorY = (displayRow.Bottom + outputRow.Top) / 2;
        using var separator = new Pen(Color.FromArgb(38, surfaceInk), .8f);
        graphics.DrawLine(separator, displayRow.Left + 28, separatorY, displayRow.Right - 6, separatorY);
        DrawControlCenterDevice(graphics, displayRow, brightness.Display, text, muted,
            DeviceFeedback(widget, ControlCenterPresentation.ControlCenterTarget.BrightnessDisplayRow, text),
            leadingIcon: TablerRuntimeIcon.Monitor, hasChoice: true);
        DrawControlCenterDevice(graphics, outputRow, snapshot?.OutputDeviceName, text, muted,
            DeviceFeedback(widget, ControlCenterPresentation.ControlCenterTarget.OutputRow, text),
            hasChoice: snapshot?.OutputDevices.Count > 1);
        DrawMicrophoneButton(graphics, widget, text, background);
        var panelBounds = MonitorRectangle(widget, ControlCenterPresentation.MediaPanel(mediaArea));
        DrawControlCenterMedia(graphics, panelBounds, snapshot, text, muted, accent, panel, surfaceInk, widget);
    }

    private Color DeviceFeedback(DesktopWidget widget, ControlCenterPresentation.ControlCenterTarget target, Color ink) =>
        Color.FromArgb(IsControlPressed(widget, target) ? 40 : IsControlHovered(widget, target) ? 23 : 0, ink);

    protected void DrawControlCenterQuickAction(Graphics graphics, RectangleF cell, ControlCenterQuickAction action,
        ControlCenterSnapshot? snapshot, Color text, Color muted, Color surfaceInk, DesktopWidget widgetRef, float titleWidth)
    {
        using var widgetView = EnterWidgetView();
        var toggle = ControlQuickActions.Toggle(action);
        var available = toggle is null || ControlCenterPresentation.ToggleAvailable(toggle.Value, snapshot);
        var on = toggle switch
        {
            ControlCenterToggle.WiFi => snapshot?.WiFiEnabled is true,
            ControlCenterToggle.Bluetooth => snapshot?.BluetoothEnabled is true,
            ControlCenterToggle.NightLight => snapshot?.NightLightEnabled is true,
            _ => false
        };
        using var path = RoundedRectangle(cell, WidgetContentVisuals.ControlTileRadius);
        var asset = WidgetContentVisuals.ControlAsset(action, snapshot);
        var tone = ContentTone(asset, surfaceInk);
        var target = ControlQuickActions.Target(action);
        var details = action == ControlCenterQuickAction.WiFi ? ControlCenterPresentation.ControlCenterTarget.WiFiDetails :
            action == ControlCenterQuickAction.Bluetooth ? ControlCenterPresentation.ControlCenterTarget.BluetoothDetails : ControlCenterPresentation.ControlCenterTarget.None;
        var hovered = available && IsControlHovered(widgetRef, target);
        var pressed = available && IsControlPressed(widgetRef, target);
        var active = available && on;
        var tint = WidgetContentVisuals.ControlTileTint(available, on, surfaceInk.R > 128, hovered, pressed);
        var fill = active
            ? Mix(surfaceInk.R > 128 ? Color.FromArgb(38, 82, 156) : Color.FromArgb(203, 225, 255), tone, tint)
            : Color.FromArgb((int)(255 * tint) + (WidgetHasBackground(widgetRef) ? 8 : 0), surfaceInk);
        using var brush = new SolidBrush(fill);
        graphics.FillPath(brush, path);

        var labelInk = available ? text : Color.FromArgb(150, muted);
        var label = ControlQuickActions.Label(action, snapshot);
        var hasDetails = ControlQuickActions.HasDetails(action);
        var groupWidth = 19 + titleWidth + (hasDetails ? 12 : 0);
        var inline = titleWidth > 0;
        var iconSize = inline ? 17f : 19f;
        var icon = action switch
        {
            ControlCenterQuickAction.WiFi => snapshot?.WiFiEnabled is false ? TablerRuntimeIcon.WifiOff : TablerRuntimeIcon.Wifi,
            ControlCenterQuickAction.Bluetooth => TablerRuntimeIcon.Bluetooth,
            ControlCenterQuickAction.NightLight => snapshot?.NightLightEnabled is false ? TablerRuntimeIcon.Sun : TablerRuntimeIcon.Moon,
            ControlCenterQuickAction.Display => TablerRuntimeIcon.Monitor,
            ControlCenterQuickAction.Cast => TablerRuntimeIcon.Cast,
            ControlCenterQuickAction.Microphone => TablerRuntimeIcon.Mic,
            ControlCenterQuickAction.ApplicationVolume => TablerRuntimeIcon.SlidersHorizontal,
            ControlCenterQuickAction.ScreenCapture => TablerRuntimeIcon.ScanLine,
            ControlCenterQuickAction.NetworkAdapters => TablerRuntimeIcon.Network,
            _ => TablerRuntimeIcon.Cog
        };
        var left = cell.X + (cell.Width - (inline ? groupWidth : iconSize)) / 2;
        TablerRuntimeIcons.Draw(graphics, icon,
            new RectangleF(left, cell.Y + (inline ? 9 : 4), iconSize, iconSize),
            active ? surfaceInk : available ? tone : Color.FromArgb(115, surfaceInk), iconSize);
        var title = inline
            ? new RectangleF(left + 19, cell.Y + 8, titleWidth, 19)
            : new RectangleF(cell.X, cell.Y + 22, cell.Width, 17);
        WidgetText(graphics, label, title, labelInk, cell.Width < 56 ? 10 : 12.5f, bold: true, centered: !inline);
        WidgetText(graphics, ControlQuickActions.Status(action, snapshot),
            new RectangleF(cell.X + 2, cell.Y + (inline ? 29 : 38), cell.Width - 4, inline ? 19 : 16), active ? text : muted,
            cell.Width < 56 ? 9 : inline ? 12 : 11.5f, centered: true);
        if (hasDetails)
        {
            var bounds = MediaRectangle(ControlCenterPresentation.QuickActionDetails(new(cell.X, cell.Y, cell.Width, cell.Height)));
            if (IsControlHovered(widgetRef, details) || IsControlPressed(widgetRef, details))
            {
                using var hoverPath = RoundedRectangle(RectangleF.Inflate(bounds, -2, -2), 5);
                using var hoverBrush = new SolidBrush(Color.FromArgb(36, labelInk));
                graphics.FillPath(hoverBrush, hoverPath);
            }
            TablerRuntimeIcons.Draw(graphics, TablerRuntimeIcon.ChevronRight,
                new(cell.Right - 15, cell.Y + (inline ? 11 : 8), 10, 12), labelInk, 12);
        }
    }

    protected void DrawControlCenterMuteButton(Graphics graphics, DesktopWidget widget, RectangleF bounds,
        Color text, Color muted, Color background)
    {
        using var widgetView = EnterWidgetView();
        var enabled = widget.Controls?.VolumeMuted is not null;
        var isMuted = widget.Controls?.VolumeMuted is true;
        var target = ControlCenterPresentation.ControlCenterTarget.VolumeMute;
        var hovered = enabled && IsControlHovered(widget, target);
        var pressed = enabled && IsControlPressed(widget, target);
        if (hovered || pressed)
        {
            var fill = Mix(background, ResolveAutoTextColor(background), WidgetContentVisuals.ControlRowTint(hovered, pressed));
            using var path = RoundedRectangle(bounds, WidgetContentVisuals.ControlRowRadius);
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
        }
        var size = pressed ? 13f : 14f;
        TablerRuntimeIcons.Draw(graphics, isMuted ? TablerRuntimeIcon.VolumeX : TablerRuntimeIcon.Volume2,
            new RectangleF(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size),
            enabled ? text : Color.FromArgb(100, muted), size);
    }

    protected static void DrawControlCenterSlider(Graphics graphics, RectangleF cell, string label, string value,
        double? percent, Color text, Color muted, Color accent, float labelInset = 0, float valueInset = 0)
    {
        WidgetText(graphics, label, new RectangleF(cell.X + labelInset, cell.Y, cell.Width / 2 - labelInset, 16), text, 12);
        WidgetText(graphics, value, new RectangleF(cell.X + cell.Width / 2, cell.Y, cell.Width / 2 - valueInset, 16), muted, 11, rightAligned: true);
        const float height = (float)WidgetContentVisuals.SliderTrackHeight;
        const float thumb = (float)WidgetContentVisuals.SliderThumbDiameter;
        var track = new RectangleF(cell.X, cell.Y + 25, cell.Width, height);
        using var trackPath = RoundedRectangle(track, height / 2);
        using var trackBrush = new SolidBrush(Color.FromArgb(WidgetContentVisuals.SliderTrackOpacity, text));
        graphics.FillPath(trackBrush, trackPath);
        if (percent is not { } level || !double.IsFinite(level)) return;
        var clamped = (float)ControlCenterPresentation.ClampPercent(level) / 100;
        var filled = track; filled.Width *= clamped;
        using var fillBrush = new SolidBrush(accent);
        if (filled.Width > 0)
        {
            using var fillPath = RoundedRectangle(filled, Math.Min(height, filled.Width) / 2);
            graphics.FillPath(fillBrush, fillPath);
        }
        var center = Math.Clamp(filled.Right, track.Left + thumb / 2, track.Right - thumb / 2);
        using var thumbBrush = new SolidBrush(Color.White);
        graphics.FillEllipse(thumbBrush, center - thumb / 2, track.Y + (height - thumb) / 2, thumb, thumb);
        using var ring = new Pen(accent, 1.6f);
        graphics.DrawEllipse(ring, center - thumb / 2, track.Y + (height - thumb) / 2, thumb, thumb);
    }

    /// <summary>
    /// The output row doubles as the device switch: clicking it advances to the
    /// next endpoint, so changing output does not need a menu.
    /// </summary>
    protected static void DrawControlCenterDevice(Graphics graphics, RectangleF bounds,
        string? deviceName, Color text, Color muted, Color rowFill, bool hasChoice, TablerRuntimeIcon? leadingIcon = null)
    {
        var name = string.IsNullOrWhiteSpace(deviceName) ? "输出设备不可用" : deviceName;
        if (rowFill.A > 0)
            DrawContentWash(graphics, bounds, rowFill, rowFill.A, WidgetContentVisuals.ControlRowRadius);
        var speaker = new RectangleF(bounds.X + 8, bounds.Y + (bounds.Height - 14) / 2, 14, 14);
        var icon = leadingIcon ?? (name.Contains("耳机") || name.Contains("headphone", StringComparison.OrdinalIgnoreCase) || name.Contains("headset", StringComparison.OrdinalIgnoreCase)
            ? TablerRuntimeIcon.Headphones : TablerRuntimeIcon.Volume2);
        TablerRuntimeIcons.Draw(graphics, icon, speaker, text, 14);
        var textWidth = Math.Max(0, bounds.Width - 30 - (hasChoice ? 16 : 0));
        WidgetText(graphics, name,
            new RectangleF(bounds.X + 28, bounds.Y, textWidth, bounds.Height), text, 12);
        if (!hasChoice) return;
        // Signals that the row cycles through devices rather than just labelling.
        TablerRuntimeIcons.Draw(graphics, TablerRuntimeIcon.ChevronDown,
            new RectangleF(bounds.Right - 20, bounds.Y + (bounds.Height - 13) / 2, 13, 13), muted, 13);
    }

    protected void DrawControlCenterMedia(Graphics graphics, RectangleF bounds,
        ControlCenterSnapshot? snapshot, Color text, Color muted, Color accent, Color fill, Color surfaceInk, DesktopWidget widgetRef)
    {
        using var widgetView = EnterWidgetView();
        using var path = RoundedRectangle(bounds, WidgetContentVisuals.ControlGroupRadius);
        using var brush = new SolidBrush(fill);
        graphics.FillPath(brush, path);

        var media = snapshot?.Media;
        var layout = new LayoutRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        CurrentControlSourceAppId = media?.SourceAppId;
        if (media is null)
        {
            DrawControlArtwork(graphics, null, MediaRectangle(ControlCenterPresentation.EmptyMediaArtwork(layout)),
                Color.FromArgb(24, text), ContentTone("content-music", text));
            WidgetText(graphics, "暂无播放",
                MediaRectangle(ControlCenterPresentation.EmptyMediaTitle(layout)), muted, WidgetContentVisuals.BodySize);
            return;
        }
        DrawControlArtwork(graphics, media?.Artwork, MediaRectangle(ControlCenterPresentation.MediaArtwork(layout)),
            Color.FromArgb(24, text), muted);
        var title = media is null ? "没有正在播放的媒体" : string.IsNullOrWhiteSpace(media.Title) ? "未知曲目" : media.Title;
        WidgetText(graphics, title, MediaRectangle(ControlCenterPresentation.MediaTitle(layout)), text, WidgetContentVisuals.BodySize, bold: true);
        WidgetText(graphics, media is null ? "" : string.IsNullOrWhiteSpace(media.Artist) ? media.Album : media.Artist,
            MediaRectangle(ControlCenterPresentation.MediaArtist(layout)), muted, 10);

        // Progress: the bar advances from the sampled position plus elapsed wall
        // clock, so it moves smoothly instead of stepping once per poll.
        if (media is { Duration.TotalSeconds: > 0 })
        {
            var now = DateTimeOffset.Now;
            var track = MediaRectangle(ControlCenterPresentation.MediaProgress(layout));
            var displayMedia = _controlSeekWidget == widgetRef.Id && _controlSeekMedia?.TrackId == media.TrackId
                ? media with { Position = _controlSeekPosition, IsPlaying = false } : media;
            using (var trackPath = RoundedRectangle(track, 2))
            using (var trackBrush = new SolidBrush(Color.FromArgb(30, surfaceInk)))
            {
                graphics.FillPath(trackBrush, trackPath);
            }
            var ratio = ControlCenterPresentation.ClampPercent(
                displayMedia.PositionNow(now).TotalSeconds / media.Duration.TotalSeconds * 100) / 100;
            if (ratio > 0)
            {
                var filled = track; filled.Width = (float)(track.Width * ratio);
                using var fillPath = RoundedRectangle(filled, 2);
                using var fillBrush = new SolidBrush(accent);
                graphics.FillPath(fillBrush, fillPath);
            }
            if (media.CanSeek)
            {
                var size = IsControlHovered(widgetRef, ControlCenterPresentation.ControlCenterTarget.MediaProgress) ||
                    IsControlPressed(widgetRef, ControlCenterPresentation.ControlCenterTarget.MediaProgress) ? 8f : 6f;
                using var knob = new SolidBrush(accent);
                graphics.FillEllipse(knob, track.X + (float)(track.Width * ratio) - size / 2, track.Y + 2 - size / 2, size, size);
            }
            WidgetText(graphics, ControlCenterPresentation.MediaTimeText(displayMedia, now),
                MediaRectangle(ControlCenterPresentation.MediaTime(layout)), muted, 9, rightAligned: true);
        }

        // Three transport buttons, drawn as glyphs: the card ships no icon font.
        var buttons = ControlCenterMediaButtons(bounds);
        var enabled = media is not null;
        DrawControlCenterMediaButton(graphics, buttons[0], TablerRuntimeIcon.SkipBack,
            enabled && media!.CanPrevious, text, muted, accent, fill, surfaceInk, widgetRef,
            ControlCenterPresentation.ControlCenterTarget.MediaPrevious);
        DrawControlCenterMediaButton(graphics, buttons[1],
            media?.IsPlaying is true ? TablerRuntimeIcon.Pause : TablerRuntimeIcon.Play,
            enabled && (media?.CanPlayPause ?? false), text, muted, accent, fill, surfaceInk, widgetRef,
            ControlCenterPresentation.ControlCenterTarget.MediaPlayPause);
        DrawControlCenterMediaButton(graphics, buttons[2], TablerRuntimeIcon.SkipForward,
            enabled && media!.CanNext, text, muted, accent, fill, surfaceInk, widgetRef,
            ControlCenterPresentation.ControlCenterTarget.MediaNext);
    }

    protected void DrawControlCenterMediaButton(Graphics graphics, RectangleF bounds,
        TablerRuntimeIcon icon, bool enabled, Color text, Color muted, Color accent, Color fill, Color surfaceInk,
        DesktopWidget widgetRef, ControlCenterPresentation.ControlCenterTarget target)
    {
        using var widgetView = EnterWidgetView();
        var hovered = enabled && IsControlHovered(widgetRef, target);
        var pressed = enabled && IsControlPressed(widgetRef, target);
        if (hovered || pressed)
        {
            // Center a pill inside the hit target, with room between buttons.
            var surface = RectangleF.Inflate(bounds, -3, -1);
            var surfaceFill = Color.FromArgb(pressed ? 48 : 28, surfaceInk);
            using var path = RoundedRectangle(surface, surface.Height / 2);
            using var brush = new SolidBrush(surfaceFill);
            using var border = new Pen(Color.FromArgb(80, accent), 1f);
            graphics.FillPath(brush, path);
            graphics.DrawPath(border, path);
        }
        var ink = enabled ? text : Color.FromArgb(90, muted);
        var size = pressed ? 14f : 15f;
        TablerRuntimeIcons.Draw(graphics, icon,
            new RectangleF(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size),
            ink, size);
    }

    /// <summary>Linear blend of two colours, always opaque.</summary>
    protected static Color Mix(Color from, Color to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(255,
            (int)Math.Round(from.R + (to.R - from.R) * t),
            (int)Math.Round(from.G + (to.G - from.G) * t),
            (int)Math.Round(from.B + (to.B - from.B) * t));
    }

    /// <summary>Icon for a switch, matched to its state so an off radio reads as off.</summary>
    protected static TablerRuntimeIcon ControlCenterToggleIcon(ControlCenterToggle toggle, bool on) => toggle switch
    {
        ControlCenterToggle.WiFi => on ? TablerRuntimeIcon.Wifi : TablerRuntimeIcon.WifiOff,
        // Bluetooth has no off variant in the font, so the same glyph serves both
        // states and the tile's fill carries the difference.
        ControlCenterToggle.Bluetooth => TablerRuntimeIcon.Bluetooth,
        _ => TablerRuntimeIcon.Moon
    };

    /// <summary>
    /// Hit rectangles of the three transport buttons. Shared with the click
    /// handler so the drawn glyph and its target cannot drift apart.
    /// </summary>
    protected static RectangleF[] ControlCenterMediaButtons(RectangleF mediaBounds)
    {
        return ControlCenterPresentation.MediaButtonRects(new(mediaBounds.X, mediaBounds.Y, mediaBounds.Width, mediaBounds.Height))
            .Select(MediaRectangle).ToArray();
    }

    /// <summary>
    /// Routes a click inside the control centre to the control under the pointer.
    /// Returns true when the click was consumed, so it does not fall through to
    /// dragging the card.
    /// </summary>
    /// <summary>
    /// Records which control is being held down, so it can render a pressed state
    /// between mouse-down and mouse-up.
    /// </summary>
    /// <summary>
    /// Which control a screen point is over. The body grid is laid out in
    /// card-local coordinates, so the card origin is removed once here and the
    /// same helper serves drawing, hover and clicks.
    /// </summary>
    protected ControlCenterPresentation.ControlCenterTarget ControlCenterTargetAt(DesktopWidget widget, PointF point)
    {
        using var widgetView = EnterWidgetView();
        var bounds = WidgetRectangle(widget);
        var body = ControlCenterPresentation.Body(bounds.Width, bounds.Height,
            WidgetCornerRadius);
        return ControlCenterPresentation.TargetAt(body, point.X - bounds.X, point.Y - bounds.Y, ControlQuickActions.For(widget),
            hasMedia: widget.Controls?.Media is not null);
    }

    protected bool BeginControlCenterPress(DesktopWidget widget, PointF point)
    {
        using var widgetView = EnterWidgetView();
        var target = ControlCenterTargetAt(widget, point);
        if (target == ControlCenterPresentation.ControlCenterTarget.None) return false;
        _controlPressedWidgetId = widget.Id;
        _controlPressedTarget = target;
        if (target == ControlCenterPresentation.ControlCenterTarget.MediaProgress) BeginControlSeek(widget, point);
        RequestVisualLayerRender();
        return true;
    }

    /// <summary>
    /// Continues a slider drag. Called for every mouse move while the button is
    /// held, so the level follows the pointer instead of only jumping on click.
    /// </summary>
    protected bool UpdateControlCenterDrag(DesktopWidget widget, PointF point)
    {
        using var widgetView = EnterWidgetView();
        if (_controlPressedWidgetId != widget.Id) return false;
        var target = _controlPressedTarget;
        if (target == ControlCenterPresentation.ControlCenterTarget.MediaProgress) { UpdateControlSeek(widget, point); return true; }
        if (target is not (ControlCenterPresentation.ControlCenterTarget.VolumeSlider
            or ControlCenterPresentation.ControlCenterTarget.BrightnessSlider)) return false;
        var body = ControlCenterPresentation.Body(
            WidgetRectangle(widget).Width, WidgetRectangle(widget).Height, WidgetCornerRadius);
        var sliders = ControlCenterPresentation.SliderArea(body);
        var half = (sliders.Width - 14) / 2;
        var bounds = WidgetRectangle(widget);
        var local = new PointF(point.X - bounds.X, point.Y - bounds.Y);
        if (target == ControlCenterPresentation.ControlCenterTarget.VolumeSlider)
        {
            _runtime.SetControlVolume(PercentFromPoint(new LayoutRect(sliders.X, sliders.Y, half, sliders.Height), local));
            return true;
        }
        _runtime.SetControlBrightness(PercentFromPoint(
            new LayoutRect(sliders.X + half + 14, sliders.Y, half, sliders.Height), local));
        return true;
    }

    protected void EndControlCenterPress()
    {
        using var widgetView = EnterWidgetView();
        _controlSeekMedia = null;
        _controlSeekWidget = null;
        if (_controlPressedWidgetId is null) return;
        _controlPressedWidgetId = null;
        _controlPressedTarget = ControlCenterPresentation.ControlCenterTarget.None;
        RequestVisualLayerRender();
    }

    protected bool HandleControlCenterClick(DesktopWidget widget, PointF point)
    {
        using var widgetView = EnterWidgetView();
        if (ConsumeClosedControlPopupClick(widget, point)) return true;
        if (HandleControlQuickAction(widget, point)) return true;
        var displayRow = MonitorRectangle(widget, ControlCenterPresentation.BrightnessDisplayRow(MonitorBody(widget)));
        if (displayRow.Contains(point))
        {
            ToggleControlCenterDeviceMenu(widget, ControlCenterPresentation.ControlCenterTarget.BrightnessDisplayRow, displayRow);
            return true;
        }
        var body = MonitorBody(widget);
        var snapshot = widget.Controls;

        if (MonitorRectangle(widget, ControlCenterPresentation.MicrophoneButton(body)).Contains(point))
        {
            ShowMicrophone(widget);
            return true;
        }

        if (MonitorRectangle(widget, ControlCenterPresentation.VolumeMixerButton(body)).Contains(point))
        {
            ShowControlCenterMixer(widget);
            return true;
        }

        if (MonitorRectangle(widget, ControlCenterPresentation.VolumeMuteButton(body)).Contains(point))
        {
            if (snapshot?.VolumeMuted is { } isMuted) _runtime.SetControlMuted(!isMuted);
            return true;
        }

        var sliders = ControlCenterPresentation.SliderArea(body);
        var half = (sliders.Width - 14) / 2;
        // Only the caption and track respond; the padding below them is dead space
        // and clicking it used to change the level by accident.
        var localPoint = new PointF(point.X - (float)GetWidgetBounds(widget).X, point.Y - (float)GetWidgetBounds(widget).Y);
        var volumeColumn = new LayoutRect(sliders.X, sliders.Y, half, sliders.Height);
        if (ControlCenterPresentation.SliderHitArea(volumeColumn).Contains(localPoint.X, localPoint.Y) &&
            snapshot?.VolumePercent is not null)
        {
            _runtime.SetControlVolume(PercentFromPoint(volumeColumn, localPoint));
            return true;
        }
        var brightnessColumn = new LayoutRect(sliders.X + half + 14, sliders.Y, half, sliders.Height);
        if (ControlCenterPresentation.SliderHitArea(brightnessColumn).Contains(localPoint.X, localPoint.Y) &&
            snapshot?.BrightnessPercent is not null)
        {
            _runtime.SetControlBrightness(PercentFromPoint(brightnessColumn, localPoint));
            return true;
        }

        var mediaArea = MonitorRectangle(widget, ControlCenterPresentation.MediaArea(body));
        var outputRow = MonitorRectangle(widget, ControlCenterPresentation.OutputRow(
            ControlCenterPresentation.MediaArea(body)));
        if (outputRow.Contains(point))
        {
            ToggleControlCenterDeviceMenu(widget, ControlCenterPresentation.ControlCenterTarget.OutputRow, outputRow);
            return true;
        }
        var mediaBounds = MonitorRectangle(widget, ControlCenterPresentation.MediaPanel(
            ControlCenterPresentation.MediaArea(body)));
        if (snapshot?.Media is { } media)
        {
            var buttons = ControlCenterMediaButtons(mediaBounds);
            for (var index = 0; index < buttons.Length; index++)
            {
                if (!buttons[index].Contains(point)) continue;
                var command = index switch
                {
                    0 => ControlCenterMediaCommand.Previous,
                    1 => ControlCenterMediaCommand.PlayPause,
                    _ => ControlCenterMediaCommand.Next
                };
                var allowed = command switch
                {
                    ControlCenterMediaCommand.Previous => media.CanPrevious,
                    ControlCenterMediaCommand.Next => media.CanNext,
                    _ => media.CanPlayPause
                };
                if (allowed) _ = _runtime.SendControlMediaCommandAsync(command);
                return true;
            }
        }
        return false;
    }

    /// <summary>Maps a point on a slider column to a 0-100 level.</summary>
    protected static double PercentFromPoint(LayoutRect area, PointF point)
    {
        if (area.Width <= 0) return 0;
        return ControlCenterPresentation.ClampPercent((point.X - area.X) / area.Width * 100);
    }

    internal ToolStripMenuItem BuildControlCenterInkMenu(DesktopWidget widget)
    {
        using var widgetView = EnterWidgetView();
        var appearance = ResolveWidgetSurface(widget);
        var lightText = widget.ControlCenterLightText ?? UsesLightText(ParseOpaqueColor(appearance.Background));
        var menu = new FluentToolStripMenuItem("文字和图标颜色");
        foreach (var light in new[] { true, false })
        {
            var item = new FluentToolStripMenuItem(light ? "浅色" : "深色") { Checked = lightText == light };
            item.Click += (_, _) =>
            {
                widget.ControlCenterLightText = light;
                foreach (ToolStripMenuItem choice in menu.DropDownItems) choice.Checked = ReferenceEquals(choice, item);
                _runtime.WidgetChanged(widget);
            };
            menu.DropDownItems.Add(item);
        }
        return menu;
    }

    protected void ToggleControlCenterDeviceMenu(DesktopWidget widget,
        ControlCenterPresentation.ControlCenterTarget target, RectangleF anchor)
    {
        using var widgetView = EnterWidgetView();
        var closingCurrent = _controlDeviceMenu is { IsDisposed: false, Visible: true } &&
            _controlDeviceWidget == widget && _controlDeviceTarget == target;
        DismissControlCenterDeviceMenu();
        if (closingCurrent) return;

        var isDisplay = target == ControlCenterPresentation.ControlCenterTarget.BrightnessDisplayRow;
        var choices = isDisplay ? new ControlCenterSnapshot
        {
            OutputDeviceId = string.IsNullOrEmpty(widget.ControlBrightnessDisplayId) ? widget.MonitorId : widget.ControlBrightnessDisplayId,
            OutputDevices = _runtime.ControlBrightnessDisplays.Select(display => new ControlCenterOutputDevice(display.Id, display.Label, false)).ToArray()
        } : widget.Controls;
        if (choices is null) return;
        var menu = BuildControlCenterOutputMenu(choices, (float)_scale,
            isDisplay ? id => _runtime.SelectControlBrightnessDisplayAsync(widget, id) : _runtime.SetControlOutputAsync);
        if (menu.Items.Count == 0) { menu.Dispose(); return; }
        _controlDeviceMenu = menu;
        _controlDeviceWidget = widget;
        _controlDeviceTarget = target;
        _controlDeviceBounds = GetWidgetBounds(widget);
        // The outside-click hook consumes a second press on this row before it
        // can reach the surface and reopen the menu on mouse-up.
        menu.ToggleSourceBounds = new Rectangle(WidgetPointToScreen(new(anchor.X, anchor.Y)),
            new Size(ToPixel(anchor.Width), ToPixel(anchor.Height)));
        menu.Opening += (_, _) => _runtime.ApplyContextMenuTheme(menu);
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_controlDeviceMenu, menu))
            {
                _controlDeviceMenu = null;
                _controlDeviceWidget = null;
            }
            // Dispose after the close animation has unwound.
            if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)menu.Dispose);
            else menu.Dispose();
        };
        ShowWidgetMenuAt(menu, new(anchor.X, anchor.Bottom));
    }

    protected void DismissControlCenterDeviceMenu()
    {
        using var widgetView = EnterWidgetView();
        var menu = _controlDeviceMenu;
        _controlDeviceMenu = null;
        _controlDeviceWidget = null;
        if (menu is not { IsDisposed: false }) return;
        menu.ToggleSourceBounds = null;
        menu.Close();
    }

    protected void RefreshControlCenterDeviceMenu()
    {
        using var widgetView = EnterWidgetView();
        if (_controlDeviceWidget is { } widget && (!HostHasActiveWidgets || !_runtime.State.Widgets.Contains(widget) ||
            !OwnsActiveWidget(widget) || GetWidgetBounds(widget) != _controlDeviceBounds)) DismissControlCenterDeviceMenu();
    }

    /// <summary>
    /// Builds the endpoint list. Split out from the popup so the contents can be
    /// tested without a window to host it.
    /// </summary>
    internal static FluentContextMenuStrip BuildControlCenterOutputMenu(ControlCenterSnapshot snapshot,
        float dpiScale = 1f, Func<string, Task>? selectOutput = null)
    {
        var menu = new FluentContextMenuStrip { PreferredDpiScale = dpiScale };
        foreach (var device in snapshot.OutputDevices)
        {
            // The tick marks what the card is showing, which during a switch can
            // briefly differ from what the OS reports as default.
            var current = string.Equals(device.Id, snapshot.OutputDeviceId, StringComparison.OrdinalIgnoreCase);
            var item = new ToolStripMenuItem(device.Name) { Checked = current };
            var id = device.Id;
            item.Click += async (_, _) => { if (selectOutput is not null) await selectOutput(id); };
            menu.Items.Add(item);
        }
        return menu;
    }
}
