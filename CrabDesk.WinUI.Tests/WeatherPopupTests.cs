using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CrabDesk.Core;
using CrabDesk.Native;
using CrabDesk.Runtime;
using Xunit;
using Automation = System.Windows.Automation.AutomationProperties;
using Forms = System.Windows.Forms;

namespace CrabDesk.WinUI.Tests;

[CollectionDefinition("Weather windows", DisableParallelization = true)]
public sealed class WeatherWindowCollection { }

[Collection("Weather windows")]
public sealed class WeatherPopupTests
{
    [Fact]
    public void ForecastPreservesScrollAndAlertsAcrossRefreshAndClosesWithOwner() => OnSta((runtime, widget, service) =>
    {
        var now = DateTimeOffset.Now;
        var cached = new WidgetWeatherSnapshot(22, 18, 26, 2, now)
        {
            Provider = WidgetWeatherService.ProviderName, AirQuality = 50, Humidity = 63, WindDirection = 270,
            AirQualityAdvice = "空气质量良好", FeelsLike = 23, Pressure = 1013, WindSpeed = 8, Pm25 = 21,
            Sunrise = now.Date.AddHours(6), Sunset = now.Date.AddHours(18), UvIndex = 4,
            Hourly = Enumerable.Range(0, 16).Select(i => new WidgetHourlyWeather(now.AddHours(i), 22 + Math.Sin(i) * 3, "晴", i == 3 ? null : 50 + i)).ToArray(),
            Daily = Enumerable.Range(0, 7).Select(i => new WidgetDailyWeather(now.AddDays(i), 15 + i, 22 + i, "多云", 20)).ToArray(),
            Alerts = [new("大风预警", "测试预警详情")], Indices = [new("运动", "适宜") { Type = "sports" }, new("洗车", "适宜") { Type = "carWash" }]
        };
        widget.Weather = cached;
        runtime.OpenWidgetWeatherDetails(widget);
        using var popup = Open<WeatherDetailsPopup>();
        Assert.Empty(service.Paths);
        Assert.Single(Find<Image>(popup));
        Assert.Contains("西风", Labels(popup));
        Assert.Contains("生活指数", Labels(popup));
        Assert.Contains("未来七天", Labels(popup));
        Assert.Contains("空气质量良好", Labels(popup));
        Assert.Equal(5, Find<System.Windows.Shapes.Polyline>(popup).Count());
        var hourly = Find<ScrollViewer>(popup).Single(s => Automation.GetName(s) == "逐小时预报");
        hourly.ScrollToHorizontalOffset(100);
        var alert = Assert.Single(Find<Expander>(popup));
        alert.IsExpanded = true;
        Pump();
        Assert.True(hourly.HorizontalOffset > 0);
        runtime.WidgetChanged(widget);
        Assert.Same(alert, Assert.Single(Find<Expander>(popup)));
        widget.Weather = cached with { Temperature = 24 };
        runtime.WidgetChanged(widget);
        Pump();
        Assert.True(Assert.Single(Find<Expander>(popup)).IsExpanded);
        Assert.Equal(100, Find<ScrollViewer>(popup).Single(s => Automation.GetName(s) == "逐小时预报").HorizontalOffset, 1);
        runtime.State.Settings.DefaultBoxAppearance.Background = "#FFF9FAFC";
        runtime.WidgetChanged(widget);
        Pump();
        Assert.Equal(249, popup.BackColor.R);
        Assert.True(Assert.Single(Find<Expander>(popup)).IsExpanded);
        Click(popup, "位置管理");
        using var locations = Open<WeatherLocationsPopup>();
        Assert.Same(popup, locations.Owner);
        Assert.True(Assert.Single(Find<TextBox>(locations)).IsKeyboardFocused);
        popup.Dismiss();
        Assert.True(locations.IsDisposed);
    });

    [Fact]
    public void SettingsSearchSelectsCityAndPreservesTheOtherCache() => OnSta((runtime, widget, service) =>
    {
        var workspace = new SettingsWorkspace(runtime, () => throw new NotSupportedException());
        var command = workspace.HandleAsync(new()
        {
            Method = "widgets.update",
            Params = JsonSerializer.SerializeToElement(new { id = widget.Id, patch = new { weatherLocations = true } })
        });
        Assert.True(command.IsCompletedSuccessfully);
        using var popup = Open<WeatherLocationsPopup>();
        Assert.Empty(service.Paths);
        var query = Assert.Single(Find<TextBox>(popup));
        query.Text = "上海";
        Press(query, Key.Enter);
        Assert.Contains("选择搜索结果即可添加位置。", Labels(popup));
        Click(popup, "上海");
        Assert.Equal("上海", widget.Location?.Name);
        Assert.Equal(24, widget.Weather?.Temperature);
        Assert.Equal(2, widget.Cities.Count);
        Click(popup, "北京");
        Assert.Equal("北京", widget.Location?.Name);
        Assert.Equal(18, widget.Weather?.Temperature);
        Assert.Equal(2, service.Paths.Count);
        Click(popup, "使用当前位置");
        Assert.True(widget.ActiveCity?.IsCurrentLocation);
        Assert.Equal(3, widget.Cities.Count);
        Click(popup, "更多位置设置");
        Assert.True(popup.IsDisposed);
        Assert.True(runtime.TryConsumeWidgetNavigation(out var id));
        Assert.Equal(widget.Id, id);
    });

    [Fact]
    public void RefreshAndSelectionUseTheRightCityAndDisposeWhenRemoved() => OnSta((runtime, widget, service) =>
    {
        DesktopWidgets.AddWeatherCity(widget, new("上海", "", "", 31, 121) { ProviderKey = "second" });
        runtime.OpenWidgetWeatherDetails(widget);
        using var popup = Open<WeatherDetailsPopup>();
        Assert.Single(service.Paths);
        Assert.Contains("24°", Labels(popup));
        var cities = Assert.Single(Find<ComboBox>(popup));
        cities.IsDropDownOpen = true;
        Pump();
        var drop = Assert.IsType<System.Windows.Controls.Primitives.Popup>(cities.Template.FindName("PART_Popup", cities));
        Assert.True(drop.IsOpen);
        Assert.Contains("北京", Children<TextBlock>(drop.Child).Select(label => label.Text));
        Press(cities, Key.Escape);
        Assert.False(cities.IsDropDownOpen);
        Assert.True(popup.Visible);
        cities.SelectedIndex = 0;
        Pump();
        Assert.Equal("北京", widget.Location?.Name);
        Assert.Contains("18°", Labels(popup));
        Click(popup, "刷新天气");
        Assert.Equal(2, service.Paths.Count);
        Assert.Contains("24°", Labels(popup));
        Assert.Equal(24, widget.Cities[1].Weather?.Temperature);
        var handle = popup.Handle;
        Assert.True(DesktopInputProxy.IsEditor(handle));
        runtime.RemoveWidget(widget);
        Assert.True(popup.IsDisposed);
        Assert.False(DesktopInputProxy.IsEditor(handle));
    });

    [Fact]
    public void SearchAndGeolocationCancelOnEditReplacementAndEscape() => OnSta((runtime, widget, service) =>
    {
        service.DelaySearch = true;
        runtime.OpenWidgetWeatherLocations(widget);
        using var popup = Open<WeatherLocationsPopup>();
        var query = Assert.Single(Find<TextBox>(popup));
        query.Text = "旧查询";
        Press(query, Key.Enter);
        var first = service.SearchToken;
        Assert.True(first.CanBeCanceled);
        query.Text = "新查询";
        Assert.True(first.IsCancellationRequested);
        Press(query, Key.Enter);
        var second = service.SearchToken;
        runtime.OpenWidgetWeatherLocations(widget);
        Assert.True(second.IsCancellationRequested);
        Assert.True(popup.IsDisposed);
        using var next = Open<WeatherLocationsPopup>();
        service.DelayLocation = true;
        Click(next, "使用当前位置");
        Assert.True(widget.IsLocating);
        Press(Assert.Single(Find<TextBox>(next)), Key.Escape);
        Assert.True(service.LocationToken.IsCancellationRequested);
        Assert.True(next.IsDisposed);
        Assert.False(widget.IsLocating);
        Assert.Single(widget.Cities);
    });

    [Fact]
    public void EmptyCityListSearchErrorsAndDeniedLocationLeaveWidgetUnchanged() => OnSta((runtime, widget, service) =>
    {
        runtime.RemoveWidgetCity(widget, widget.Cities.Single().Id);
        runtime.OpenWidgetWeatherDetails(widget);
        using var details = Open<WeatherDetailsPopup>();
        Assert.Contains(Labels(details), text => text.Contains("暂无天气数据"));
        Assert.False(Find<Button>(details).Single(b => Automation.GetName(b) == "刷新天气").IsEnabled);
        runtime.OpenWidgetWeatherLocations(widget);
        using var popup = Open<WeatherLocationsPopup>();
        Assert.True(details.IsDisposed);
        Assert.Contains("尚未添加位置", Labels(popup));
        var query = Assert.Single(Find<TextBox>(popup));
        Press(query, Key.Enter);
        Assert.Empty(service.Paths);
        Assert.Contains("输入城市名后搜索。", Labels(popup));
        query.Text = "无结果";
        service.EmptySearch = true;
        Click(popup, "搜索城市");
        Assert.Contains(Labels(popup), text => text.Contains("未找到位置"));
        service.FailSearch = true;
        query.Text = "断网";
        Click(popup, "搜索城市");
        Assert.Contains(Labels(popup), text => text.Contains("搜索失败"));
        service.DenyLocation = true;
        Click(popup, "使用当前位置");
        Assert.True(widget.LocationAccessDenied);
        Assert.Contains(widget.Error, Labels(popup));
        Assert.Empty(widget.Cities);
        Assert.All(service.Paths, path => Assert.EndsWith("/search", path));
    });

    [Fact]
    public void PlacementUsesNegativeCoordinatesAndClampsSmallMonitors()
    {
        Assert.Equal(new System.Drawing.Rectangle(-592, 16, 420, 760),
            WeatherPopup.Place(new(-1500, 0, 1500, 900), new(-160, 16, 100, 100), new(420, 760)));
        Assert.Equal(new System.Drawing.Rectangle(24, 24, 276, 156),
            WeatherPopup.Place(new(0, 0, 300, 180), new(380, 500, 80, 80), new(420, 760)));
        Assert.DoesNotContain(typeof(CrabDeskRuntime).Assembly.GetReferencedAssemblies(),
            reference => reference.Name is "CrabDesk.WinUI" or "Microsoft.WinUI" or "Microsoft.UI.Xaml");
    }

    private static T Open<T>() where T : WeatherPopup
    {
        Pump();
        var popup = Assert.Single(Forms.Application.OpenForms.OfType<T>());
        Assert.True(popup.Visible);
        return popup;
    }

    private static void Press(FrameworkElement element, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        element.RaiseEvent(args);
        Assert.True(args.Handled);
        Pump();
    }

    private static void Click(WeatherPopup popup, string name)
    {
        var button = Find<Button>(popup).Single(b => Automation.GetName(b) == name);
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
    }

    private static IEnumerable<string> Labels(WeatherPopup popup) => Find<TextBlock>(popup).Select(t => t.Text);
    private static IEnumerable<T> Find<T>(WeatherPopup popup) => Children<T>(popup.ContentView);
    private static IEnumerable<T> Children<T>(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var item in Children<T>(child)) yield return item;
        }
    }

    private static void Pump()
    {
        Forms.Application.DoEvents();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void OnSta(Action<CrabDeskRuntime, DesktopWidget, WeatherHandler> test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            using var fixture = new WidgetCenterRuntimeTests.Fixture();
            var runtime = fixture.Runtime;
            using var service = new WeatherHandler();
            using var client = new HttpClient(service);
            using var weather = new WidgetWeatherService(client);
            void Set(string field, object value) => typeof(CrabDeskRuntime)
                .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(runtime, value);
            try
            {
                Set("_widgetRequests", new Dictionary<Guid, CancellationTokenSource>());
                Set("_weatherRetryAt", new Dictionary<Guid, DateTimeOffset>());
                Set("_widgetWeatherService", weather);
                Set("_widgetLocationService", service);
                runtime.State.Settings.Appearance.AnimationEnabled = false;
                runtime.WidgetWeatherDetailsRequested += runtime.ShowWeatherDetails;
                runtime.WidgetWeatherLocationsRequested += runtime.ShowWeatherLocations;
                var widget = new DesktopWidget { Kind = DesktopWidgetKind.Weather, Bounds = new(50, 50, 200, 200) };
                runtime.State.Widgets.Add(widget);
                DesktopWidgets.AddWeatherCity(widget, new("北京", "", "", 39, 116) { ProviderKey = "first" }).Weather =
                    new(18, 12, 22, 0, DateTimeOffset.Now) { Provider = WidgetWeatherService.ProviderName };
                test(runtime, widget, service);
            }
            catch (Exception failure) { error = failure; }
            finally
            {
                foreach (var popup in Forms.Application.OpenForms.OfType<WeatherPopup>().ToArray()) popup.Dispose();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private sealed class WeatherHandler : HttpMessageHandler, IWidgetLocationService
    {
        internal List<string> Paths { get; } = [];
        internal bool DelaySearch, DelayLocation, EmptySearch, FailSearch, DenyLocation;
        internal CancellationToken SearchToken, LocationToken;
        public async Task<WidgetCoordinates> GetPositionAsync(WidgetLocationAnchor? anchor, CancellationToken token)
        {
            LocationToken = token;
            if (DenyLocation) throw new UnauthorizedAccessException();
            if (DelayLocation) await Task.Delay(Timeout.Infinite, token);
            return new(35, 110);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (path.EndsWith("/search"))
            {
                SearchToken = token;
                if (FailSearch) throw new HttpRequestException();
                if (EmptySearch) return new(HttpStatusCode.OK) { Content = new StringContent("[]") };
                if (DelaySearch) await Task.Delay(Timeout.Infinite, token);
            }
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(path switch
                {
                    _ when path.EndsWith("/search") => """[{"name":"上海","latitude":31,"longitude":121,"locationKey":"second"}]""",
                    _ when path.EndsWith("/geo") => """[{"name":"定位城市","latitude":35,"longitude":110,"locationKey":"third"}]""",
                    _ => """{"current":{"temperature":{"value":24},"weather":0},"forecastDaily":{"temperature":{"value":[{"from":28,"to":20}]}}}"""
                })
            };
        }
    }
}
