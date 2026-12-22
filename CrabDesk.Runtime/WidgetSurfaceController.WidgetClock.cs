using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using CrabDesk.Core;

namespace CrabDesk.Runtime;

internal abstract partial class WidgetSurfaceController
{
    internal static void DrawClockWidget(Graphics graphics, DesktopWidget widget, RectangleF body, Color text, Color muted, DateTime now,
        Color? background = null, Color? accent = null)
    {
        using var typography = WidgetTextRendering.Begin(graphics, widget);
        var local = WidgetClockPresentation.Face(body.Width, body.Height);
        if (local.Width <= 0) return;
        var face = new LayoutRect(body.X + local.X, body.Y + local.Y, local.Width, local.Height);
        var circle = new RectangleF((float)face.X, (float)face.Y, (float)face.Width, (float)face.Height);
        var solid = IsWidgetSolid(widget);
        var dialColor = background is { } card
            ? Mix(card, text, solid ? .06 : .09)
            : text.GetBrightness() > .5f ? Color.FromArgb(26, 26, 26) : Color.FromArgb(250, 250, 250);
        var handColor = solid ? accent ?? ContentTone("content-cpu", text) : Color.FromArgb(230, text);
        using var fill = new SolidBrush(dialColor);
        using var rim = new Pen(solid ? Color.FromArgb(65, handColor) : Color.FromArgb(35, text), 1);
        graphics.FillEllipse(fill, circle); graphics.DrawEllipse(rim, circle);
        PointF Point(double degrees, double fraction)
        {
            var point = WidgetClockPresentation.PointOnFace(face, degrees, fraction);
            return new((float)point.X, (float)point.Y);
        }
        using var hourTick = new Pen(Color.FromArgb(solid ? 220 : 192, solid ? handColor : text), 1.7f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var minuteTick = new Pen(Color.FromArgb(55, text), .8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (var tick = 0; tick < 60; tick++)
        {
            var major = tick % 5 == 0;
            graphics.DrawLine(major ? hourTick : minuteTick, Point(tick * 6, major ? .79 : .865), Point(tick * 6, .9));
        }
        var labelSize = (float)Math.Clamp(face.Width * .085, 8, 12);
        var boxSize = (float)(face.Width * .2);
        foreach (var hour in new[] { 12, 3, 6, 9 })
        {
            var point = Point(hour * 30, .62);
            WidgetText(graphics, hour.ToString(CultureInfo.InvariantCulture), new(point.X - boxSize / 2, point.Y - boxSize / 2, boxSize, boxSize),
                Color.FromArgb(210, text), labelSize, centered: true);
        }
        var hands = WidgetClockPresentation.Hands(now);
        var center = Point(0, 0);
        using var hourPen = new Pen(text, (float)Math.Clamp(face.Width * .027, 2.2, 4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var minutePen = new Pen(handColor, (float)Math.Clamp(face.Width * .018, 1.6, 2.8)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        graphics.DrawLine(hourPen, center, Point(hands.Hour, .46));
        graphics.DrawLine(minutePen, center, Point(hands.Minute, .72));
        if (widget.ShowSeconds)
        {
            using var secondPen = new Pen(ContentTone("content-muted", text), 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(secondPen, Point(hands.Second, -.17), Point(hands.Second, .82));
        }
        var pivot = (float)Math.Clamp(face.Width * .024, 2.2, 3.5);
        using var pivotFill = new SolidBrush(solid ? handColor : text);
        graphics.FillEllipse(pivotFill, center.X - pivot, center.Y - pivot, pivot * 2, pivot * 2);
        using var pivotCenter = new SolidBrush(ResolveAutoTextColor(text));
        graphics.FillEllipse(pivotCenter, center.X - 1, center.Y - 1, 2, 2);
        var culture = CultureInfo.GetCultureInfo("zh-CN");
        if (WidgetClockPresentation.IsLandscape(body.Width, body.Height))
        {
            var left = (float)(face.X + face.Width + 18); var available = body.Right - left;
            WidgetText(graphics, now.ToString(widget.ShowSeconds ? "HH:mm:ss" : "HH:mm", culture),
                new(left, body.Y + body.Height / 2 - 29, available, 34), text, 26, bold: true);
            WidgetText(graphics, now.ToString("M月d日 · ddd", culture),
                new(left, body.Y + body.Height / 2 + 12, available, 20), muted, 10.5f);
        }
    }
}
