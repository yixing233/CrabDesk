using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CrabDesk.Core;
using Automation = System.Windows.Automation.AutomationProperties;

namespace CrabDesk.Runtime;

internal sealed class WeatherLocationsPopup : WeatherPopup
{
    private readonly WeatherDetailsPopup? _details;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _searchRequest;
    private readonly TextBox _query;
    private readonly TextBlock _heading, _status;
    private readonly StackPanel _results = new(), _saved = new();
    private readonly Button _locate;
    private (Guid Id, string Label)[] _cityLabels = [];
    private Guid? _activeId;
    private bool _busy;

    protected override bool CanDismissOnDeactivate => _details is not null && !Widget.IsLocating;

    internal WeatherLocationsPopup(CrabDeskRuntime runtime, DesktopWidget widget, MonitorLayout monitor,
        WeatherDetailsPopup? details = null) : base(runtime, widget, monitor, "位置管理", 314, 520)
    {
        _details = details;
        var content = new StackPanel();
        content.Children.Add(Label("添加位置", 12, true));
        _query = new TextBox
        {
            Foreground = ForegroundInk, CaretBrush = ForegroundInk, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13, MaxLength = 128
        };
        Automation.SetName(_query, "搜索并添加天气位置");
        var hint = Label("输入城市名，按 Enter 搜索");
        hint.Margin = new Thickness(10, 0, 0, 0);
        hint.IsHitTestVisible = false;
        var search = IconButton(TablerRuntimeIcon.Search, "搜索城市", 30);
        search.Click += async (_, _) => await SearchAsync();
        var row = new DockPanel();
        DockPanel.SetDock(search, System.Windows.Controls.Dock.Right);
        row.Children.Add(search);
        var input = new Grid();
        input.Children.Add(_query);
        input.Children.Add(hint);
        row.Children.Add(input);
        content.Children.Add(new Border { Child = row, Background = RowInk, BorderBrush = TrackInk,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 6, 0, 0) });
        _query.TextChanged += (_, _) =>
        {
            hint.Visibility = _query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ResetSearch();
        };
        _query.PreviewKeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter) { args.Handled = true; await SearchAsync(); }
            else if (args.Key == Key.Down && _results.Children.Count > 0)
            { args.Handled = true; _results.Children[0].Focus(); }
        };
        _status = Label("");
        _status.Visibility = Visibility.Collapsed;
        _status.Margin = new Thickness(0, 8, 0, 0);
        Automation.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        content.Children.Add(_status);
        content.Children.Add(ChoiceList(_results, "搜索结果", 156));
        _heading = Label("", 12, true);
        _heading.Margin = new Thickness(0, 14, 0, 6);
        content.Children.Add(_heading);
        content.Children.Add(ChoiceList(_saved, "已保存的天气位置", 220));
        Body.Children.Add(ScrollContent(content));
        _locate = TextButton("使用当前位置");
        _locate.Background = RowInk;
        _locate.Click += async (_, _) =>
        {
            ResetSearch();
            await Runtime.LocateWidgetWeatherAsync(Widget, _lifetime.Token);
            if (!IsClosing) Status(Widget.Error);
        };
        Footer.Children.Add(_locate);
        var more = TextButton("更多位置设置");
        more.HorizontalAlignment = HorizontalAlignment.Left;
        more.Margin = new Thickness(0, 4, 0, 0);
        more.Click += (_, _) =>
        {
            Dismiss();
            _details?.Dismiss();
            Runtime.OpenWidgetEditor(Widget.Id);
        };
        Footer.Children.Add(more);
    }

    private ScrollViewer ChoiceList(StackPanel list, string name, int maxHeight)
    {
        var scroll = ScrollContent(list);
        scroll.MaxHeight = maxHeight;
        Automation.SetName(scroll, name);
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Contained);
        return scroll;
    }

    private Button CityButton(string name, bool selected)
    {
        var button = TextButton(name);
        button.Height = 32;
        button.ToolTip = name;
        var label = (TextBlock)button.Content;
        label.FontSize = 12;
        label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        var row = new DockPanel();
        if (selected)
        {
            button.Background = HoverInk;
            var check = Glyph(TablerRuntimeIcon.Check, 14);
            check.Margin = new Thickness(4, 0, 8, 0);
            DockPanel.SetDock(check, System.Windows.Controls.Dock.Right);
            row.Children.Add(check);
            Automation.SetItemStatus(button, "当前城市");
        }
        button.Content = row;
        row.Children.Add(label);
        row.SetBinding(FrameworkElement.WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = button });
        return button;
    }

    protected override void FocusInitialControl() => _query.Focus();

    protected override void OnEscape()
    {
        if (_results.Children.Count == 0 && _searchRequest is null) { Dismiss(); return; }
        ResetSearch();
        _query.Focus();
    }

    protected override void UpdateWeather(bool paletteChanged)
    {
        if (_busy != Widget.IsLocating)
        {
            _busy = Widget.IsLocating;
            _locate.IsEnabled = !_busy;
            ((TextBlock)_locate.Content).Text = _busy ? "正在定位…" : "使用当前位置";
        }
        if (!paletteChanged && _activeId == Widget.ActiveCityId &&
            _cityLabels.SequenceEqual(Widget.Cities.Select(c => (c.Id, c.DisplayName)))) return;
        if (_activeId != Widget.ActiveCityId)
        {
            _status.Text = "";
            _status.Visibility = Visibility.Collapsed;
        }
        _activeId = Widget.ActiveCityId;
        _cityLabels = Widget.Cities.Select(c => (c.Id, c.DisplayName)).ToArray();
        _heading.Text = _cityLabels.Length == 0 ? "尚未添加位置" : $"已保存位置 · {_cityLabels.Length}";
        var hadFocus = _saved.IsKeyboardFocusWithin;
        _saved.Children.Clear();
        foreach (var (id, label) in _cityLabels)
        {
            var button = CityButton(label, id == _activeId);
            button.Click += async (_, _) =>
            {
                if (IsClosing || id == Widget.ActiveCityId) return;
                ResetSearch();
                Runtime.SelectWidgetCity(Widget, id);
                await Runtime.RefreshWidgetWeatherAsync(Widget, force: false);
                if (!IsClosing && Widget.ActiveCityId == id) Status(Widget.Error);
            };
            _saved.Children.Add(button);
            if (hadFocus && id == _activeId) button.Focus();
        }
        FitContentHeight();
    }

    private void Status(string message)
    {
        _status.Text = message;
        _status.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        FitContentHeight();
    }

    private void ResetSearch()
    {
        _searchRequest?.Cancel();
        _searchRequest = null;
        _results.Children.Clear();
        if (_status.Text.Length > 0) Status("");
    }

    private async Task SearchAsync()
    {
        ResetSearch();
        var text = _query.Text.Trim();
        if (text.Length == 0) { Status("输入城市名后搜索。"); return; }
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _searchRequest = request;
        Status("正在搜索位置…");
        try
        {
            var results = await Runtime.SearchWidgetCitiesAsync(text, request.Token);
            if (IsClosing || request.IsCancellationRequested) return;
            foreach (var location in results)
            {
                var result = CityButton(location.ToString(), false);
                result.Click += async (_, _) => await AddLocationAsync(location);
                _results.Children.Add(result);
            }
            Status(results.Count == 0 ? "未找到位置，换个名称试试。" : "选择搜索结果即可添加位置。");
        }
        catch (OperationCanceledException)
        {
            if (!IsClosing && !request.IsCancellationRequested) Status("搜索超时，请重试。");
        }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or System.Text.Json.JsonException or
            InvalidOperationException or InvalidDataException or FormatException or KeyNotFoundException)
        {
            if (!IsClosing && !request.IsCancellationRequested) Status("搜索失败，请检查网络后重试。");
        }
        finally { if (_searchRequest == request) _searchRequest = null; }
    }

    private async Task AddLocationAsync(WeatherLocation location)
    {
        if (IsClosing || !Runtime.State.Widgets.Contains(Widget)) return;
        _query.Clear();
        _query.Focus();
        Runtime.AddWidgetCity(Widget, location);
        var id = Widget.ActiveCityId;
        await Runtime.RefreshWidgetWeatherAsync(Widget, force: false, cancellationToken: _lifetime.Token);
        if (!IsClosing && Widget.ActiveCityId == id)
            Status(string.IsNullOrEmpty(Widget.Error) ? $"已切换到 {location.Name}" : Widget.Error);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_lifetime.IsCancellationRequested)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
