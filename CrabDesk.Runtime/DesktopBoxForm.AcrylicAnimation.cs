using System.Drawing;
using System.Drawing.Drawing2D;

namespace CrabDesk.Runtime;

internal sealed partial class DesktopBoxForm
{
    // Only the moving layers' footprint is saved. The rest of the monitor
    // remains in the persistent foreground bitmap between animation ticks.
    private sealed record AcrylicAnimationCache(
        Bitmap Background, Rectangle Pixels, int First, int End,
        (Guid Id, RectangleF Bounds, bool Moving)[] Layers, RectangleF[] Behind);

    private AcrylicAnimationCache? _acrylicAnimationCache;

    private void ReleaseAcrylicAnimationCache()
    {
        _acrylicAnimationCache?.Background.Dispose();
        _acrylicAnimationCache = null;
    }

    private int FirstAnimatingLayer()
    {
        if (_heightAnimations.Count == 0 || !IsPartialAnimationOnly || _scrollAnimationKey is not null ||
            _tabTransitions.Count != 0 || _widgetDragging || _widgetResizing ||
            _calendarToolTipWidgetId is not null || _calendarToolTipBitmap is not null ||
            IncomingBoxTransforms.Any()) return -1;
        return _boxes.FindIndex(box => _heightAnimations.ContainsKey(box.Box.Id));
    }

    private (Guid Id, RectangleF Bounds, bool Moving) AnimationLayer(BoxGeometry geometry)
    {
        var id = geometry.Box.Id;
        if (!_heightAnimations.ContainsKey(id)) return (id, geometry.Bounds, false);
        // A compact header can shift horizontally as well as change width.
        var bounds = geometry.Box.Bounds;
        return (id, new((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height), true);
    }

    private void CaptureAcrylicBackground(Bitmap bitmap, List<RectangleF> behind, int first)
    {
        var layers = _boxes.Select(AnimationLayer).ToArray();
        var area = layers[first].Bounds;
        var end = first + 1;
        // Include upper layers that can sample or cover the moving pixels.
        // Unrelated layers above the last such box stay in the foreground.
        var margin = 8 + AcrylicOverlapBlur.SamplingMargin(_scale, _runtime.State.Settings.Appearance.AcrylicBlurStrength);
        for (var i = end; i < layers.Length; i++)
        {
            if (!layers[i].Moving && !RectangleF.Inflate(area, margin, margin).IntersectsWith(layers[i].Bounds))
                continue;
            // Keep intervening layers in their original painting order.
            while (end <= i) area = RectangleF.Union(area, layers[end++].Bounds);
        }
        // Include antialiased strokes, including on fractionally scaled monitors.
        area.Inflate(4, 4);
        var pixels = Rectangle.Intersect(new Rectangle(Point.Empty, bitmap.Size), Rectangle.FromLTRB(
            (int)Math.Floor(area.Left * _scale), (int)Math.Floor(area.Top * _scale),
            (int)Math.Ceiling(area.Right * _scale), (int)Math.Ceiling(area.Bottom * _scale)));
        if (pixels.Width <= 0 || pixels.Height <= 0) return;
        _acrylicAnimationCache = new(bitmap.Clone(pixels, bitmap.PixelFormat), pixels, first, end, layers, behind.ToArray());
    }

    private bool TryPaintAcrylicAnimation(Bitmap bitmap)
    {
        var cache = _acrylicAnimationCache;
        if (cache is null) return false;
        if (cache.First != FirstAnimatingLayer() || cache.Layers.Length != _boxes.Count)
        {
            ReleaseAcrylicAnimationCache();
            return false;
        }
        for (var i = 0; i < _boxes.Count; i++)
        {
            if (cache.Layers[i] == AnimationLayer(_boxes[i])) continue;
            ReleaseAcrylicAnimationCache();
            return false;
        }

        // Restore unfiltered pixels before applying the moving box's overlap
        // blur. Sampling the preceding frame would blur the same text again.
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.DrawImageUnscaled(cache.Background, cache.Pixels.Location);
        }
        var clip = new RectangleF(0, 0, (float)(bitmap.Width / _scale), (float)(bitmap.Height / _scale));
        clip.Inflate(8, 8);
        var behind = new List<RectangleF>(cache.Behind.Length + cache.End - cache.First);
        behind.AddRange(cache.Behind);
        PaintAcrylicBoxes(bitmap, clip, behind, cache.First, cache.End);
        return true;
    }
}
