using CrabDesk.Core;
using CrabDesk.Runtime;

internal sealed class AcrylicMaterialProbe(string output)
{
    private static readonly (int Blur, double Opacity, int? WidgetBlur)[] Variants =
    [
        (0, 0, null), (25, 0, null), (50, 0, null), (75, 0, null), (100, 0, null),
        (0, .25, null), (0, 1, null), (0, 0, 100), (100, 0, 0), (0, 0, 0)
    ];

    private readonly List<(double Box, double Widget)> _samples = [];

    internal void Configure(int index, CrabDeskState state, DesktopAcrylicHost host)
    {
        if (!host.EffectsEnabled) throw new InvalidOperationException("Enable Windows transparency effects before testing.");
        var (blur, opacity, independent) = Variants[index];
        var appearance = state.Settings.Appearance;
        appearance.AcrylicBlurStrength = blur;
        state.Boxes.Single().Appearance.BackgroundOpacity = opacity;
        appearance.WidgetAcrylic.FollowBoxAppearance = independent is null;
        appearance.WidgetAcrylic.BlurStrength = independent ?? blur;
        appearance.WidgetAcrylic.BackgroundOpacity = 0;
        host.SetBlurStrength(blur);
    }

    internal bool Measure(int index, Rectangle bounds)
    {
        var (blur, opacity, independent) = Variants[index];
        var name = $"blur-{blur}-opacity-{opacity * 100:0}" + (independent is null ? "" : $"-widget-{independent}");
        using var shot = Capture(bounds);
        shot.Save(Path.Combine(output, name + ".png"));
        var box = Gradient(shot, 80, 180);
        var widget = Gradient(shot, 464, 180);
        Console.WriteLine($"{name} box={box:F3} widget={widget:F3}");
        _samples.Add((box, widget));
        if (_samples.Count < Variants.Length) return false;

        CheckCurve(_samples.Select(s => s.Box).ToArray(), "box");
        CheckCurve(_samples.Select(s => s.Widget).ToArray(), "widget");
        if (_samples[7].Widget >= _samples[7].Box * .6 ||
            _samples[8].Box >= _samples[8].Widget * .6 ||
            Math.Abs(_samples[9].Widget - _samples[0].Widget) > .15)
            throw new InvalidOperationException("Independent widget blur did not update correctly.");
        return true;
    }

    private static void CheckCurve(double[] values, string surface)
    {
        if (values[0] < 1 || Enumerable.Range(1, 4).Any(i => values[i] >= values[i - 1]) ||
            values[5] >= values[0] || values[6] >= values[5] * .1)
            throw new InvalidOperationException($"Unexpected {surface} blur or opacity response.");
    }

    // Fixed areas within the synthetic windows, away from text and hover controls.
    private static double Gradient(Bitmap image, int start, int y) => Enumerable.Range(start, 220)
        .Average(x => Math.Abs(image.GetPixel(x + 1, y).G - image.GetPixel(x, y).G));

    private static Bitmap Capture(Rectangle bounds)
    {
        var shot = new Bitmap(bounds.Width, bounds.Height);
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(bounds.Location, Point.Empty, shot.Size);
        if (shot.GetPixel(32, 30).G >= 230 && shot.GetPixel(96, 30).G <= 65) return shot;
        shot.Dispose();
        throw new InvalidOperationException("The synthetic pattern is obscured or misplaced.");
    }

    internal async Task CheckCenterAsync(Rectangle bounds)
    {
        // Reuse the host's STA dispatcher and the clear final frame. Exercise
        // the real center composition without opening the user's widget center.
        using var panel = new ProbePanel
        {
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true,
            StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None,
            Bounds = new Rectangle(bounds.X + 48, bounds.Y + 120, 700, 200)
        };
        using var center = new WidgetCenterComposition(panel.Handle);
        using var frame = DesktopLayerBitmapFactory.Create(700, 200);
        using (var graphics = Graphics.FromImage(frame))
        {
            graphics.Clear(Color.Transparent);
            graphics.FillRectangle(Brushes.Lime, 8, 8, 10, 10);
        }
        panel.Show();
        double clear = 0;
        foreach (var enabled in new[] { false, true })
        {
            center.SetAcrylic(enabled);
            center.Present(frame, 1);
            await Task.Delay(300);
            using var image = Capture(bounds);
            var value = Gradient(image, 80, 180);
            Console.WriteLine($"center acrylic={enabled} gradient={value:F3}");
            image.Save(Path.Combine(output, $"center-{enabled}.png"));
            var marker = image.GetPixel(60, 132);
            if (marker.G < 230 || marker.R > 25 || marker.B > 25)
                throw new InvalidOperationException("The widget center foreground is not visible.");
            if (!enabled) clear = value;
            else if (clear < 1 || value >= clear * .85)
                throw new InvalidOperationException("The widget center backdrop did not blur.");
        }
    }

    private sealed class ProbePanel : Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }
}
