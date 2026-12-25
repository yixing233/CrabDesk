using CrabDesk.Core;

namespace CrabDesk.Runtime;

internal sealed class FileShelfTransition(bool compact = false)
{
    private double _elapsed, _duration;
    private double _start, _x1, _x2, _y1;
    private double _velocity;
    private double _target = 1;
    public double Progress { get; private set; } = 1;
    public bool IsRunning => _elapsed < _duration;

    public void SetTarget(bool expanded)
    {
        var target = expanded ? 1d : 0d;
        if (target == _target) return;
        _target = target;
        _start = Progress;
        _elapsed = 0;
        (_duration, _x1, _x2) = compact
            ? (expanded ? .16 : .19, .24, .34)
            : expanded ? (.30, .26, .23) : (.22, .36, .62);
        _duration *= Math.Sqrt(Math.Abs(_target - _start));
        // Match the incoming slope on reversal, keeping the curve inside the screen bounds.
        _y1 = Math.Clamp(_start + _velocity * _duration * _x1, 0, 1);
    }

    public void Reset(bool expanded)
    {
        _elapsed = _duration = 0;
        Progress = _target = expanded ? 1 : 0;
        _velocity = 0;
    }

    public void Advance(double seconds)
    {
        if (!IsRunning || seconds <= 0) return;
        _elapsed += seconds;
        if (_elapsed >= _duration)
        {
            Reset(_target == 1);
            return;
        }

        // Solve x(t) for elapsed time before evaluating the cubic Bézier position y(t).
        var time = _elapsed / _duration;
        var t = time;
        for (var i = 0; i < 6; i++)
        {
            var error = Cubic(0, _x1, _x2, 1, t) - time;
            if (Math.Abs(error) < 1e-8) break;
            t = Math.Clamp(t - error / Slope(0, _x1, _x2, 1, t), 0, 1);
        }
        Progress = Cubic(_start, _y1, _target, _target, t);
        _velocity = Slope(_start, _y1, _target, _target, t) / Slope(0, _x1, _x2, 1, t) / _duration;
    }

    private static double Cubic(double a, double b, double c, double d, double t)
    {
        var u = 1 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    private static double Slope(double a, double b, double c, double d, double t)
    {
        var u = 1 - t;
        return 3 * (u * u * (b - a) + 2 * u * t * (c - b) + t * t * (d - c));
    }

    public static LayoutRect Interpolate(LayoutRect collapsed, LayoutRect expanded, double progress)
    {
        if (progress <= 0) return collapsed;
        if (progress >= 1) return expanded;
        return new(
            collapsed.X + (expanded.X - collapsed.X) * progress,
            collapsed.Y + (expanded.Y - collapsed.Y) * progress,
            collapsed.Width + (expanded.Width - collapsed.Width) * progress,
            collapsed.Height + (expanded.Height - collapsed.Height) * progress);
    }
}
