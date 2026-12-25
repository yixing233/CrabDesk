using System.Diagnostics;
using CrabDesk.Core;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CrabDesk.Runtime;

internal sealed partial class FileShelfWindow
{
    private readonly FileShelfTransition _transition = new();
    private readonly FileShelfTransition _retraction = new(compact: true);
    private readonly TranslateTransform _shellOffset = new();
    private readonly TranslateTransform _panelOffset = new();
    private readonly TranslateTransform _tabOffset = new();
    private readonly TranslateTransform _tabIconOffset = new();
    private long _lastMotionFrame;
    private long _collapsedIdleSince;
    private bool _retracted;
    private UIElement? _panelFocus;
    private bool IsMotionRunning => _transition.IsRunning || _retraction.IsRunning;
    private LayoutRect CollapsedTabBounds => FileShelfPlacement.Retracted(
        FileShelfPlacement.Collapsed(_expanded, _workArea, _edge, DpiScale), _edge, 1 - _retraction.Progress);

    private void TransitionTo(bool expanded, bool animate = true)
    {
        _transition.SetTarget(expanded);
        _retracted = false; _collapsedIdleSince = 0;
        _retraction.SetTarget(true);
        StartMotion(animate);
    }

    private void Retract(bool retracted)
    {
        if (_retracted == retracted) return;
        _retracted = retracted;
        _retraction.SetTarget(!retracted);
        StartMotion(animate: true);
    }

    private void StartMotion(bool animate)
    {
        if (!animate || !_runtime.State.Settings.Appearance.AnimationEnabled || !SystemParameters.ClientAreaAnimation)
        {
            StopMotion();
            _transition.Reset(!_collapsed);
            _retraction.Reset(!_retracted);
            ApplyMotion();
            return;
        }
        if (!IsMotionRunning || _lastMotionFrame != 0) return;
        _lastMotionFrame = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += MotionFrame;
        ApplyMotion();
    }

    private void MotionFrame(object? sender, EventArgs args)
    {
        if (_closed) { StopMotion(); return; }
        var now = Stopwatch.GetTimestamp();
        var seconds = Stopwatch.GetElapsedTime(_lastMotionFrame, now).TotalSeconds;
        _transition.Advance(seconds);
        _retraction.Advance(seconds);
        _lastMotionFrame = now;
        ApplyMotion();
        if (!IsMotionRunning)
        {
            StopMotion();
            _insideSince = _outsideSince = 0;
        }
    }

    private void StopMotion()
    {
        if (_lastMotionFrame == 0) return;
        CompositionTarget.Rendering -= MotionFrame;
        _lastMotionFrame = 0;
    }

    private void ApplyMotion()
    {
        MoveSurface(FileShelfTransition.Interpolate(CollapsedTabBounds, _expanded, _transition.Progress));
    }

    private void UpdateMotionContent(LayoutRect bounds)
    {
        var progress = _transition.Progress;
        var scale = DpiScale;
        var tab = CollapsedTabBounds;
        View.Shell.Width = bounds.Width / scale;
        View.Shell.Height = bounds.Height / scale;
        _shellOffset.X = (bounds.X - WindowBounds.X) / scale;
        _shellOffset.Y = (bounds.Y - WindowBounds.Y) / scale;
        // Canvas keeps the full-size file layout stable while the HWND reveals
        // or clips it. Neither the file names nor the toolbar reflow per frame.
        View.Panel.Width = Math.Max(1, _expanded.Width / scale - 2);
        View.Panel.Height = Math.Max(1, _expanded.Height / scale - 2);
        _panelOffset.X = progress == 1 ? 0 : (_expanded.X - bounds.X) / scale + 1 - progress;
        _panelOffset.Y = progress == 1 ? 0 : (_expanded.Y - bounds.Y) / scale + 1 - progress;
        View.Tab.Width = tab.Width / scale;
        View.Tab.Height = tab.Height / scale;
        _tabOffset.X = (tab.X - bounds.X) / scale - progress;
        _tabOffset.Y = (tab.Y - bounds.Y) / scale - progress;
        // Preserve the full pointer target while only revealing a narrow grip at rest.
        var visibleTab = FileShelfPlacement.Visible(tab, _workArea);
        var horizontal = _edge is FileShelfDockEdge.Top or FileShelfDockEdge.Bottom;
        var inset = 4 + 5 * (1 - _retraction.Progress);
        var margin = _edge switch
        {
            FileShelfDockEdge.Left => new Thickness(-12, 3, inset, 3),
            FileShelfDockEdge.Right => new Thickness(inset, 3, -12, 3),
            FileShelfDockEdge.Top => new Thickness(3, -12, 3, inset),
            _ => new Thickness(3, inset, 3, -12)
        };
        View.GripFace.Margin = margin;
        View.Grip.Width = horizontal ? 16 : 3;
        View.Grip.Height = horizontal ? 3 : 16;
        _tabIconOffset.X = (visibleTab.X + visibleTab.Width / 2 - tab.X - tab.Width / 2) / scale +
            (_edge == FileShelfDockEdge.Left ? -inset : _edge == FileShelfDockEdge.Right ? inset : 0) / 2;
        _tabIconOffset.Y = (visibleTab.Y + visibleTab.Height / 2 - tab.Y - tab.Height / 2) / scale +
            (_edge == FileShelfDockEdge.Top ? -inset : _edge == FileShelfDockEdge.Bottom ? inset : 0) / 2;
        View.Grip.Opacity = 1 - FadeRange(_retraction.Progress, .08, .5);
        View.GripIcon.Opacity = FadeRange(_retraction.Progress, .4, .96);
        View.Panel.Opacity = FadeRange(progress, .23, .86);
        View.Tab.Opacity = 1 - FadeRange(progress, .04, .32);
        if (progress > 0) View.Panel.Visibility = Visibility.Visible;
        if (progress < 1) View.Tab.Visibility = Visibility.Visible;
        // Transfer focus before hiding the control. Hover must never activate a background shelf.
        if (progress == 0 && View.Panel.Visibility == Visibility.Visible)
        {
            _panelFocus = FocusManager.GetFocusedElement(View) as UIElement;
            FocusManager.SetFocusedElement(View, View.Tab);
            View.Panel.Visibility = Visibility.Collapsed;
        }
        if (progress == 1 && View.Tab.Visibility == Visibility.Visible)
        {
            FocusManager.SetFocusedElement(View, _panelFocus is { IsVisible: true, IsEnabled: true } ? _panelFocus : View.Add);
            _panelFocus = null;
            View.Tab.Visibility = Visibility.Collapsed;
        }
        View.Panel.IsHitTestVisible = !_collapsed && progress >= .85;
        View.Tab.IsHitTestVisible = _collapsed;
    }

    private static double FadeRange(double value, double start, double end)
    {
        var progress = Math.Clamp((value - start) / (end - start), 0, 1);
        return progress * progress * (3 - 2 * progress);
    }
}
