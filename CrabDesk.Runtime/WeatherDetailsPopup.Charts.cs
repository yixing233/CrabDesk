using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CrabDesk.Core;
using Automation = System.Windows.Automation.AutomationProperties;

namespace CrabDesk.Runtime;

internal sealed partial class WeatherDetailsPopup
{
    private void Forecast(string title, ScrollViewer scroll, params (string Label, Brush Ink)[] legend)
    {
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, ink) in legend)
        {
            var text = Label(name, 11);
            text.Foreground = ink;
            text.Margin = new Thickness(0, 0, 10, 0);
            actions.Children.Add(text);
        }
        var previous = IconButton(TablerRuntimeIcon.ChevronLeft, title + "上一段");
        var next = IconButton(TablerRuntimeIcon.ChevronRight, title + "下一段");
        previous.Click += (_, _) => scroll.PageLeft();
        next.Click += (_, _) => scroll.PageRight();
        scroll.ScrollChanged += (_, _) =>
        {
            previous.IsEnabled = scroll.HorizontalOffset > 0;
            next.IsEnabled = scroll.HorizontalOffset < scroll.ScrollableWidth;
        };
        actions.Children.Add(previous);
        actions.Children.Add(next);
        DockPanel.SetDock(actions, System.Windows.Controls.Dock.Right);
        heading.Children.Add(actions);
        heading.Children.Add(Label(title, 14, true));
        var stack = new StackPanel();
        stack.Children.Add(heading);
        Automation.SetName(scroll, title);
        stack.Children.Add(scroll);
        _cards.Children.Add(Card(stack));
    }

    private ScrollViewer HourlyChart(IReadOnlyList<WidgetHourlyWeather> hours)
    {
        var canvas = new Canvas { Width = Math.Max(288, hours.Count * 56), Height = 164 };
        var min = hours.Min(h => h.Temperature); var max = hours.Max(h => h.Temperature);
        var aqis = hours.Where(h => h.AirQuality.HasValue).Select(h => h.AirQuality!.Value).ToArray();
        var minAqi = aqis.Length == 0 ? 0 : aqis.Min(); var maxAqi = aqis.Length == 0 ? 1 : aqis.Max();
        var temperature = new Polyline { Stroke = _warm, StrokeThickness = 2 };
        Polyline? air = null;
        for (var i = 0; i < hours.Count; i++)
        {
            var hour = hours[i]; var x = 28 + i * 56;
            var y = 26 + (max - hour.Temperature) / Math.Max(2, max - min) * 36;
            temperature.Points.Add(new(x, y)); PlotLabel(canvas, $"{hour.Temperature:0}°", x, y - 24, _warm);
            if (hour.AirQuality is { } aqi)
            {
                if (air is null) { air = new Polyline { Stroke = _green, StrokeThickness = 2, StrokeDashArray = [3, 3] }; canvas.Children.Add(air); }
                var ay = 91 + (maxAqi - aqi) / Math.Max(10, maxAqi - minAqi) * 22;
                air.Points.Add(new(x, ay)); PlotLabel(canvas, $"{aqi:0}", x, ay + 6, _green);
            }
            else air = null;
            PlotLabel(canvas, hour.Time.ToString("HH:mm"), x, 144, SecondaryInk);
        }
        temperature.ToolTip = "气温和 AQI 使用独立刻度";
        canvas.Children.Add(temperature);
        return Horizontal(canvas);
    }

    private ScrollViewer DailyChart(IReadOnlyList<WidgetDailyWeather> days)
    {
        var canvas = new Canvas { Width = Math.Max(288, days.Count * 72), Height = 184 };
        var min = days.Min(d => d.Minimum); var max = days.Max(d => d.Maximum);
        var highs = new Polyline { Stroke = _warm, StrokeThickness = 2 }; var lows = new Polyline { Stroke = _cool, StrokeThickness = 2 };
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i]; var x = 36 + i * 72;
            PlotLabel(canvas, day.Date.ToString("MM/dd"), x, 0, ForegroundInk);
            PlotLabel(canvas, day.Condition, x, 22, SecondaryInk);
            var high = 70 + (max - day.Maximum) / Math.Max(2, max - min) * 60;
            var low = 70 + (max - day.Minimum) / Math.Max(2, max - min) * 60;
            highs.Points.Add(new(x, high)); lows.Points.Add(new(x, low));
            PlotLabel(canvas, $"{day.Maximum:0}°", x, high - 23, _warm);
            PlotLabel(canvas, $"{day.Minimum:0}°", x, low + 5, _cool);
            if (day.PrecipitationProbability is { } rain) PlotLabel(canvas, $"降水 {rain:0}%", x, 159, SecondaryInk);
        }
        canvas.Children.Add(highs); canvas.Children.Add(lows);
        return Horizontal(canvas);
    }
    private static ScrollViewer Horizontal(UIElement content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.HorizontalOnly
    };

    private void PlotLabel(Canvas canvas, string value, double x, double y, Brush brush)
    {
        var label = Label(value, 11);
        label.Foreground = brush;
        label.Width = Math.Min(70, x * 2);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextAlignment = TextAlignment.Center;
        label.ToolTip = value;
        canvas.Children.Add(label);
        Canvas.SetLeft(label, x - label.Width / 2);
        Canvas.SetTop(label, y);
    }
}
