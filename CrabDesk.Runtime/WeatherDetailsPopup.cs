using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CrabDesk.Core;
using Automation = System.Windows.Automation.AutomationProperties;

namespace CrabDesk.Runtime;

internal sealed partial class WeatherDetailsPopup : WeatherPopup
{
    private readonly ComboBox _cities = new() { Height = 30, DisplayMemberPath = nameof(WidgetWeatherCity.DisplayName) };
    private readonly Button _locations, _refresh;
    private readonly TextBlock _updated, _error, _empty;
    private readonly StackPanel _cards = new();
    private readonly HashSet<WidgetWeatherAlert> _expandedAlerts = [];
    private WeatherLocationsPopup? _manager;
    private WidgetWeatherSnapshot? _rendered;
    private string[] _cityLabels = [];
    private bool _updating;
    private ScrollViewer? _hourlyScroll, _dailyScroll;
    private Brush _warm = null!, _cool = null!, _green = null!;

    internal WeatherDetailsPopup(CrabDeskRuntime runtime, DesktopWidget widget, MonitorLayout monitor)
        : base(runtime, widget, monitor, "天气详情", 420, 760)
    {
        _locations = IconButton(TablerRuntimeIcon.MapPin, "位置管理", 28);
        _refresh = IconButton(TablerRuntimeIcon.RefreshCw, "刷新天气", 28);
        HeaderActions.Children.Insert(0, _locations);
        HeaderActions.Children.Insert(1, _refresh);
        _locations.Click += (_, _) => ShowLocations();
        _refresh.Click += async (_, _) => await Runtime.RefreshWidgetWeatherAsync(Widget);
        Automation.SetName(_cities, "天气城市");
        _cities.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(CityTemplate);
        _cities.Foreground = ForegroundInk;
        _cities.Background = RowInk;
        _cities.BorderBrush = TrackInk;
        _cities.ItemContainerStyle = (Style)System.Windows.Markup.XamlReader.Parse(CityItemStyle);
        _cities.ApplyTemplate();
        if (_cities.Template.FindName("Arrow", _cities) is ContentControl arrow)
            arrow.Content = Glyph(TablerRuntimeIcon.ChevronDown, 14);
        _cities.SelectionChanged += async (_, _) =>
        {
            if (_updating || _cities.SelectedItem is not WidgetWeatherCity city || city.Id == Widget.ActiveCityId) return;
            Runtime.SelectWidgetCity(Widget, city.Id);
            await Runtime.RefreshWidgetWeatherAsync(Widget, force: false);
        };
        var heading = new StackPanel();
        heading.Children.Add(_cities);
        _updated = Label("");
        _updated.Margin = new Thickness(0, 6, 0, 0);
        heading.Children.Add(_updated);
        _error = Label("");
        _error.Margin = new Thickness(0, 6, 0, 0);
        heading.Children.Add(_error);
        Body.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Body.RowDefinitions.Add(new());
        Body.Children.Add(heading);
        var content = new StackPanel();
        _empty = Label("", 14);
        content.Children.Add(_empty);
        content.Children.Add(_cards);
        var scroll = ScrollContent(content);
        scroll.Margin = new Thickness(0, 12, 0, 0);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
    }

    private void ShowLocations()
    {
        if (_manager is { IsDisposed: false }) { _manager.Activate(); return; }
        var manager = new WeatherLocationsPopup(Runtime, Widget, Monitor, this);
        _manager = manager;
        manager.Disposed += (_, _) =>
        {
            _manager = null;
            if (!IsClosing && !IsDisposed && ContainsFocus) _locations.Focus();
        };
        manager.Present(this);
    }

    protected override void FocusInitialControl() => HeaderClose.Focus();

    protected override void OnEscape()
    {
        if (_cities.IsDropDownOpen) _cities.IsDropDownOpen = false;
        else base.OnEscape();
    }

    protected override void UpdateWeather(bool paletteChanged)
    {
        if (paletteChanged)
        {
            _cities.Resources["CityPanel"] = Dark ? Ink(43, 46, 51) : Ink(252, 252, 252);
            _cities.Resources["CityText"] = ForegroundInk.Clone();
        }
        HeaderTitle.Text = Widget.Location?.Name ?? "天气详情";
        _updating = true;
        try
        {
            if (!_cities.Items.OfType<WidgetWeatherCity>().SequenceEqual(Widget.Cities) ||
                !_cityLabels.SequenceEqual(Widget.Cities.Select(c => c.DisplayName)))
            {
                _cityLabels = Widget.Cities.Select(c => c.DisplayName).ToArray();
                _cities.ItemsSource = Widget.Cities.ToArray();
            }
            _cities.SelectedItem = Widget.ActiveCity;
            _cities.Visibility = Widget.Cities.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _updating = false; }

        _refresh.IsEnabled = !Widget.IsLoading && !Widget.IsLocating && Widget.Location is not null;
        _error.Text = Widget.Error;
        _error.Visibility = string.IsNullOrWhiteSpace(Widget.Error) ? Visibility.Collapsed : Visibility.Visible;
        var weather = Widget.Weather;
        _updated.Text = weather is null ? "" : $"{weather.Provider} · {(weather.PublishedAt ?? weather.FetchedAt):MM/dd HH:mm} 更新" +
            (Widget.IsLocating ? " · 正在定位…" : Widget.IsLoading ? " · 正在刷新…" : "");
        _updated.Visibility = weather is null ? Visibility.Collapsed : Visibility.Visible;
        _empty.Text = Widget.IsLocating ? "正在获取当前位置…" : Widget.IsLoading ? "正在获取天气…" : "暂无天气数据，请在位置管理中定位或添加城市。";
        _empty.Visibility = weather is null ? Visibility.Visible : Visibility.Collapsed;
        if (!paletteChanged && ReferenceEquals(_rendered, weather)) return;

        var hourlyOffset = _hourlyScroll?.HorizontalOffset ?? 0;
        var dailyOffset = _dailyScroll?.HorizontalOffset ?? 0;
        _hourlyScroll = _dailyScroll = null;
        _rendered = weather;
        _cards.Children.Clear();
        if (weather is null) return;
        _warm = Dark ? Ink(242, 184, 75) : Ink(156, 97, 0);
        _cool = Dark ? Ink(100, 184, 232) : Ink(23, 103, 156);
        _green = Dark ? Ink(92, 206, 181) : Ink(20, 118, 110);
        _cards.Children.Add(Card(Summary(weather)));
        _cards.Children.Add(Card(Metrics(weather)));
        if (!string.IsNullOrWhiteSpace(weather.AirQualityAdvice))
            _cards.Children.Add(Section(Label(weather.AirQualityAdvice)));
        if (weather.Hourly.Count > 0)
        {
            _hourlyScroll = HourlyChart(weather.Hourly);
            _hourlyScroll.ScrollToHorizontalOffset(hourlyOffset);
            Forecast("逐小时预报", _hourlyScroll, ("气温 °C", _warm), ("AQI", _green));
        }
        if (weather.Daily.Count > 0)
        {
            _dailyScroll = DailyChart(weather.Daily);
            _dailyScroll.ScrollToHorizontalOffset(dailyOffset);
            Forecast("未来七天", _dailyScroll, ("最高温", _warm), ("最低温", _cool));
        }
        _expandedAlerts.IntersectWith(weather.Alerts);
        if (weather.Alerts.Count > 0)
        {
            _cards.Children.Add(Section(Label($"气象预警 · {weather.Alerts.Count}", 14, true)));
            foreach (var alert in weather.Alerts)
            {
                var detail = Label(alert.Detail);
                detail.Margin = new Thickness(0, 8, 0, 0);
                var expander = new Expander { Header = Label(alert.Title, 13, true), Content = detail,
                    IsExpanded = _expandedAlerts.Contains(alert), HorizontalContentAlignment = HorizontalAlignment.Stretch };
                Automation.SetName(expander, alert.Title);
                expander.Expanded += (_, _) => _expandedAlerts.Add(alert);
                expander.Collapsed += (_, _) => _expandedAlerts.Remove(alert);
                _cards.Children.Add(Card(expander));
            }
        }
        if (weather.Indices.Count > 0)
        {
            _cards.Children.Add(Section(Label("生活指数", 14, true)));
            var grid = new UniformGrid { Columns = 2 };
            foreach (var index in weather.Indices) grid.Children.Add(IndexCard(index));
            _cards.Children.Add(grid);
        }
    }

    private static SolidColorBrush Ink(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

    private static TextBlock Section(TextBlock label)
    {
        label.Margin = new Thickness(0, 2, 0, 10);
        return label;
    }

    private Border Card(UIElement child) => new()
    {
        Child = child, Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12),
        CornerRadius = new CornerRadius(Math.Clamp(Runtime.State.Settings.Appearance.CornerRadius, 0, 12)),
        Background = RowInk, BorderBrush = TrackInk, BorderThickness = new Thickness(1)
    };

    private Grid Summary(WidgetWeatherSnapshot weather)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var current = new StackPanel();
        current.Children.Add(Label($"{weather.Temperature:0.#}°", 48));
        current.Children.Add(Label(weather.Description, 15, true));
        var range = Label($"今日  {weather.Minimum:0}° / {weather.Maximum:0}°");
        range.Margin = new Thickness(0, 8, 0, 0);
        current.Children.Add(range);
        grid.Children.Add(current);
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = WidgetIconCatalog.GetWeatherName(weather, DateTimeOffset.Now);
        using var stream = typeof(WidgetColorIcons).Assembly.GetManifestResourceStream($"CrabDesk.Runtime.Assets.WidgetIcons.{name}.png");
        if (stream is not null)
        {
            var icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            side.Children.Add(new Image { Source = icon, Width = 64, Height = 64 });
        }
        if (weather.AirQuality is { } aqi)
        {
            var quality = Label($"AQI {aqi:0}", 12, true);
            quality.Foreground = _green;
            quality.HorizontalAlignment = HorizontalAlignment.Center;
            side.Children.Add(quality);
        }
        Grid.SetColumn(side, 1);
        grid.Children.Add(side);
        return grid;
    }

    private UniformGrid Metrics(WidgetWeatherSnapshot weather)
    {
        var cells = new UniformGrid { Columns = 3 };
        var values = new[] { ("体感", Unit(weather.FeelsLike, "°")), ("湿度", Unit(weather.Humidity, "%")), ("风速", Unit(weather.WindSpeed, " km/h")),
            ("气压", Unit(weather.Pressure, " hPa")), ("紫外线", Unit(weather.UvIndex, "")), ("日出 / 日落", $"{Time(weather.Sunrise)} / {Time(weather.Sunset)}"),
            ("PM2.5", Unit(weather.Pm25, " μg/m³")), ("风向", Wind(weather.WindDirection)), ("空气质量", Unit(weather.AirQuality, " AQI")) };
        foreach (var (title, value) in values)
        {
            var cell = new StackPanel { Margin = new Thickness(2, 5, 0, 5) };
            cell.Children.Add(Label(title, 11));
            cell.Children.Add(Label(value, 13, true));
            cells.Children.Add(cell);
        }
        return cells;
    }

    private Border IndexCard(WidgetWeatherIndex index)
    {
        var icon = Glyph(index.Type switch
        {
            "uvIndex" or "feelsLike" => TablerRuntimeIcon.Thermometer,
            "humidity" => TablerRuntimeIcon.Droplets,
            "pressure" => TablerRuntimeIcon.Gauge,
            "carWash" => TablerRuntimeIcon.Car,
            "sports" => TablerRuntimeIcon.BallBasketball,
            _ => TablerRuntimeIcon.InfoCircle
        });
        icon.Foreground = index.Type switch { "uvIndex" or "feelsLike" => _warm, "humidity" or "pressure" => _cool, _ => _green };
        icon.Margin = new Thickness(0, 0, 8, 0);
        var heading = new StackPanel { Orientation = Orientation.Horizontal };
        heading.Children.Add(icon);
        heading.Children.Add(Label(index.Name));
        var stack = new StackPanel();
        stack.Children.Add(heading);
        stack.Children.Add(Label(index.Value, 18, true));
        var card = Card(stack);
        card.Margin = new Thickness(0, 0, 8, 8);
        return card;
    }

    private static string Unit(double? value, string unit) => value is { } number ? $"{number:0.#}{unit}" : "—";
    private static string Time(DateTimeOffset? value) => value?.ToString("HH:mm") ?? "—";
    private const string CityItemStyle = """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBoxItem">
          <Setter Property="Foreground" Value="{DynamicResource CityText}"/>
          <Setter Property="Template"><Setter.Value>
            <ControlTemplate TargetType="ComboBoxItem">
              <Border x:Name="Item" Background="Transparent" Padding="8,6" CornerRadius="4">
                <TextBlock Text="{Binding DisplayName}" TextTrimming="CharacterEllipsis"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsSelected" Value="True"><Setter TargetName="Item" Property="Background" Value="{DynamicResource MixerHover}"/></Trigger>
                <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="Item" Property="Background" Value="{DynamicResource MixerTrack}"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value></Setter>
        </Style>
        """;

    private const string CityTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid>
            <Border x:Name="Frame" CornerRadius="6" BorderThickness="1" Background="{TemplateBinding Background}"
                    BorderBrush="{TemplateBinding BorderBrush}">
              <DockPanel Margin="10,0,8,0">
                <ContentControl x:Name="Arrow" DockPanel.Dock="Right" VerticalAlignment="Center" Focusable="False"/>
                <TextBlock VerticalAlignment="Center" TextTrimming="CharacterEllipsis"
                           Text="{Binding SelectedItem.DisplayName, RelativeSource={RelativeSource TemplatedParent}}"/>
              </DockPanel>
            </Border>
            <ToggleButton Focusable="False" ClickMode="Press" Cursor="Hand"
                          IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
              <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border Background="Transparent"/></ControlTemplate></ToggleButton.Template>
            </ToggleButton>
            <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" Focusable="False"
                   IsOpen="{TemplateBinding IsDropDownOpen}">
              <Border Background="{DynamicResource CityPanel}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1"
                      Width="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"
                      CornerRadius="6" Padding="4">
                <ScrollViewer MaxHeight="220" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocusWithin" Value="True">
              <Setter TargetName="Frame" Property="BorderBrush" Value="{DynamicResource MixerAccent}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """;
    private static string Wind(double? angle) => angle is { } degrees ? new[] { "北风", "东北风", "东风", "东南风", "南风", "西南风", "西风", "西北风" }[(int)Math.Round(((degrees % 360 + 360) % 360) / 45) % 8] : "—";
}
