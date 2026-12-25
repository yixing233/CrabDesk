namespace CrabDesk.Runtime;

internal static class DesktopMotion
{
    internal const int OpenBoxMs = 280;
    internal const int CloseBoxMs = 220;
    internal const int PopupMs = 180;
    internal const int FeedbackMs = 120;
    internal const float PanelX = .22f;
    internal const float PanelEndX = .36f;

    internal static double Open(double time) => Ease(time, PanelX, PanelEndX, 1);
    // A box grows on two axes. Start at rest so the first frame doesn't jump.
    internal static double ExpandBox(double time) => Ease(time, .30, .28, 0);
    internal static double BoxReveal(double height, double header, double expanded) =>
        Math.Clamp((height - header) / Math.Max(1, expanded - header), 0, 1);

    // The geometry already follows the timing curve. Anchor the hand-off to the
    // visible portion of the box, including when a frame is skipped.
    internal static double BoxFade(double reveal, double start, double end)
    {
        var t = Math.Clamp((reveal - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }
    internal static double Close(double time) => Ease(time, .4, .2, 0);
    internal static double Popup(double time) => Ease(time, .16, .3, 1);
    internal static double Feedback(double time) => Ease(time, .2, .2, 0);

    // CSS cubic-bezier(x1, y1, x2, 1). Solve the time axis before sampling Y.
    private static double Ease(double time, double x1, double x2, double y1)
    {
        if (time <= 0) return 0;
        if (time >= 1) return 1;
        var t = time;
        for (var i = 0; i < 7; i++)
        {
            var u = 1 - t;
            var error = 3 * u * t * (u * x1 + t * x2) + t * t * t - time;
            if (Math.Abs(error) < 1e-7) break;
            var slope = 3 * (u * u * x1 + 2 * u * t * (x2 - x1) + t * t * (1 - x2));
            t = Math.Clamp(t - error / slope, 0, 1);
        }
        return t * (3 * (1 - t) * (1 - t) * y1 + t * (3 - 2 * t));
    }
}
