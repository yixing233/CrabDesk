using System.Text.Json;
using CrabDesk.Core;

namespace CrabDesk.Runtime;

public sealed partial class SettingsWorkspace
{
    private DesktopWidget FindWidget(JsonElement args)
    {
        var id = Id(args);
        return runtime.State.Widgets.FirstOrDefault(widget => widget.Id == id)
            ?? throw new InvalidOperationException("组件已不存在，请刷新列表。");
    }

    private object WidgetSummary(DesktopWidget widget)
    {
        var translation = runtime.State.Settings.WidgetTranslation;
        var mode = widget.NetworkDisplayMode == NetworkWidgetDisplayMode.LegacyChart
            ? NetworkWidgetDisplayMode.Curve : widget.NetworkDisplayMode;
        return new
        {
            widget.Id, Kind = Wire(widget.Kind), widget.Title, widget.MonitorId,
            Placement = Wire(widget.Placement), Size = Wire(widget.Size), widget.Bounds, widget.IsLocked,
            BackgroundMaterial = widget.BackgroundMaterial switch
            {
                WidgetBackgroundMaterial.Solid => "solid",
                WidgetBackgroundMaterial.Transparent => "transparent",
                _ => "acrylic"
            },
            ColorTheme = Wire(widget.ColorTheme),
            Typography = new { widget.FontFamily, FontScale = widget.FontScale * 100, widget.FontWeight, Italic = widget.FontItalic },
            Clock = new { widget.Use24HourClock, widget.ShowSeconds },
            Lyrics = new
            {
                FontFamily = widget.LyricsFontFamily, FontSize = widget.LyricsFontSize, FontWeight = widget.LyricsFontWeight,
                Italic = widget.LyricsFontStyle == WidgetLyricsFontStyle.Italic, LineSpacing = widget.LyricsLineSpacing,
                OffsetMilliseconds = widget.LyricsOffsetMilliseconds, WordHighlight = widget.LyricsWordHighlight,
                TransparentBackground = widget.LyricsTransparentBackground, LightText = widget.LyricsLightText
            },
            Network = new
            {
                DisplayMode = Wire(mode), ProcessSort = Wire(widget.NetworkProcessSort),
                AdapterId = widget.NetworkAdapterId, LatencyTarget = widget.NetworkLatencyTarget
            },
            FileShelf = new
            {
                FloatingEnabled = widget.FileShelfFloating.Enabled, widget.FileShelfFloating.AutoHide,
                Mode = Wire(widget.FileShelfMode), ItemCount = widget.FileShelfItems.Count
            },
            Translation = new
            {
                translation.BaseUrl, translation.Model, HasApiKey = !string.IsNullOrEmpty(translation.ApiKey),
                translation.ReuseConversation, translation.ConversationIdleMinutes,
                Prompt = widget.Kind == DesktopWidgetKind.Translation ? translation.PromptTemplate : "", widget.TargetLanguage
            },
            Tasks = widget.Tasks.Select(task => new { task.Id, task.Text, task.IsCompleted, task.DateRangeText }).ToArray(),
            Text = widget.Kind == DesktopWidgetKind.Note ? widget.Text : ""
        };
    }

    private async Task<bool> RemoveWidgetAsync(DesktopWidget widget)
    {
        if (widget.Kind == DesktopWidgetKind.FileShelf)
        {
            if (widget.FileShelfBusy) throw new InvalidOperationException("中转站正在处理文件，请稍后重试。");
            await runtime.ClearFileShelfAsync(widget);
            if (widget.FileShelfItems.Count > 0) throw new InvalidOperationException(widget.FileShelfStatus);
        }
        runtime.RemoveWidget(widget);
        return true;
    }

    // Each control submits one change. Reject ambiguous patches before any setter runs.
    private static JsonProperty SingleChange(JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object) throw new JsonException();
        var fields = patch.EnumerateObject();
        if (!fields.MoveNext()) throw new JsonException();
        var field = fields.Current;
        if (fields.MoveNext()) throw new JsonException();
        return field;
    }

    private object UpdateWidget(DesktopWidget widget, JsonElement patch)
    {
        var field = SingleChange(patch);
        var value = field.Value;
        if (widget.Kind == DesktopWidgetKind.FileShelf && field.Name != "fileShelf")
            throw new InvalidOperationException("文件中转站仅支持全局悬浮窗设置。");
        switch (field.Name)
        {
            case "placement":
                var placement = Choice<WidgetPlacement>(value);
                if (placement == WidgetPlacement.Center)
                {
                    if (!runtime.State.Settings.WidgetCenter.Enabled) throw new InvalidOperationException("请先开启组件中心。");
                    runtime.MoveWidgetToCenter(widget);
                }
                else if (placement == WidgetPlacement.Desktop) runtime.MoveWidgetToDesktop(widget);
                else throw new JsonException();
                break;
            case "size":
                var size = Choice<DesktopWidgetSize>(value);
                if (!DesktopWidgets.SupportedSizes(widget).Contains(size)) throw new JsonException();
                runtime.ResizeWidget(widget, size);
                break;
            case "bounds" when DesktopWidgets.SupportsFreeResize(widget.Kind):
                var bounds = Bounds(value, widget.Bounds);
                runtime.ResizeWidget(widget, bounds.Width, bounds.Height);
                break;
            case "monitorId" when widget.Placement == WidgetPlacement.Desktop:
                var monitor = Text(value, 1024);
                if (!runtime.Monitors.Any(item => item.Id == monitor)) throw new InvalidOperationException("显示器已断开。");
                runtime.MoveWidgetToMonitor(widget, monitor);
                break;
            case "task" when widget.Kind == DesktopWidgetKind.Todo:
                UpdateTask(widget, SingleChange(value));
                break;
            case "weatherLocations" when widget.Kind == DesktopWidgetKind.Weather && Flag(value):
                runtime.OpenWidgetWeatherLocations(widget);
                break;
            case "lyrics" when widget.Kind == DesktopWidgetKind.Lyrics:
                UpdateLyrics(widget, SingleChange(value));
                break;
            case "network" when widget.Kind == DesktopWidgetKind.Network:
                UpdateNetwork(widget, SingleChange(value));
                break;
            case "fileShelf" when widget.Kind == DesktopWidgetKind.FileShelf:
                UpdateShelf(widget, SingleChange(value));
                break;
            case "translation" when widget.Kind == DesktopWidgetKind.Translation:
                UpdateTranslation(widget, SingleChange(value));
                break;
            default:
                UpdateAppearance(widget, field);
                runtime.WidgetChanged(widget);
                break;
        }
        return WidgetSummary(widget);
    }

    private static void UpdateAppearance(DesktopWidget widget, JsonProperty field)
    {
        var value = field.Value;
        switch (field.Name)
        {
            case "title": widget.Title = Text(value, 128).Trim(); break;
            case "isLocked": widget.IsLocked = Flag(value); break;
            case "backgroundMaterial" when widget.Kind != DesktopWidgetKind.Lyrics:
                widget.BackgroundMaterial = Text(value, 16) switch
                {
                    "solid" => WidgetBackgroundMaterial.Solid,
                    "acrylic" => WidgetBackgroundMaterial.Acrylic,
                    "transparent" => WidgetBackgroundMaterial.Transparent,
                    _ => throw new JsonException()
                };
                break;
            case "colorTheme": widget.ColorTheme = Choice<WidgetColorTheme>(value); break;
            case "typography":
                var font = SingleChange(value);
                switch (font.Name)
                {
                    case "fontScale": widget.FontScale = Number(font.Value, 75, 150) / 100; break;
                    case "italic": widget.FontItalic = Flag(font.Value); break;
                    default: throw new JsonException();
                }
                break;
            case "clock" when widget.Kind == DesktopWidgetKind.Clock:
                var clock = SingleChange(value);
                switch (clock.Name)
                {
                    case "showSeconds": widget.ShowSeconds = Flag(clock.Value); break;
                    case "use24HourClock": widget.Use24HourClock = Flag(clock.Value); break;
                    default: throw new JsonException();
                }
                break;
            default: throw new JsonException();
        }
    }

    private void UpdateTask(DesktopWidget widget, JsonProperty change)
    {
        if (change.Name == "add")
        {
            if (runtime.SaveWidgetTask(widget, null, Text(change.Value, 500)) is null) throw new JsonException();
            return;
        }
        var id = Id(change.Value);
        var task = widget.Tasks.FirstOrDefault(item => item.Id == id)
            ?? throw new InvalidOperationException("待办已不存在，请刷新列表。");
        switch (change.Name)
        {
            case "complete":
                if (task.IsCompleted != Flag(Field(change.Value, "isCompleted"))) runtime.ToggleWidgetTask(widget, id);
                break;
            case "remove": runtime.RemoveWidgetTask(widget, id); break;
            case "dates": runtime.EditWidgetTaskDates(widget, id); break;
            default: throw new JsonException();
        }
    }

    private void UpdateLyrics(DesktopWidget widget, JsonProperty change)
    {
        var value = change.Value;
        var spacing = widget.LyricsLineSpacing;
        var size = widget.LyricsFontSize;
        var offset = widget.LyricsOffsetMilliseconds;
        var highlight = widget.LyricsWordHighlight;
        switch (change.Name)
        {
            case "lightText": runtime.SetLyricsLightText(widget, value.ValueKind == JsonValueKind.Null ? null : Flag(value)); return;
            case "transparentBackground": runtime.SetLyricsTransparentBackground(widget, Flag(value)); return;
            case "fontSize": size = Number(value, 14, 48); break;
            case "lineSpacing": spacing = Number(value, 1, 3); break;
            case "offsetMilliseconds": offset = Integer(value, -10000, 10000); break;
            case "wordHighlight": highlight = Flag(value); break;
            default: throw new JsonException();
        }
        runtime.SetLyricsOptions(widget, spacing, size, offset, highlight);
    }

    private void UpdateNetwork(DesktopWidget widget, JsonProperty change)
    {
        switch (change.Name)
        {
            case "displayMode":
                var mode = Choice<NetworkWidgetDisplayMode>(change.Value);
                if (!DesktopWidgets.OfferedNetworkDisplayModes.Contains(mode)) throw new JsonException();
                runtime.SetNetworkDisplayMode(widget, mode);
                break;
            case "processSort": runtime.SetNetworkProcessSort(widget, Choice<NetworkProcessSort>(change.Value)); break;
            case "latencyTarget": runtime.ConfigureNetworkWidget(widget, widget.NetworkAdapterId, Text(change.Value, 255)); break;
            default: throw new JsonException();
        }
    }

    private void UpdateShelf(DesktopWidget widget, JsonProperty change)
    {
        var floating = widget.FileShelfFloating;
        switch (change.Name)
        {
            case "mode": runtime.SetFileShelfMode(widget, Choice<WidgetFileShelfMode>(change.Value)); break;
            case "floatingEnabled": runtime.SetFileShelfFloating(widget, Flag(change.Value), floating.AutoHide); break;
            case "autoHide": runtime.SetFileShelfFloating(widget, floating.Enabled, Flag(change.Value)); break;
            default: throw new JsonException();
        }
    }

    private void UpdateTranslation(DesktopWidget widget, JsonProperty change)
    {
        var settings = runtime.State.Settings.WidgetTranslation;
        var url = settings.BaseUrl;
        var key = settings.ApiKey;
        var model = settings.Model;
        var reuse = settings.ReuseConversation;
        var idle = settings.ConversationIdleMinutes;
        switch (change.Name)
        {
            case "baseUrl": url = Text(change.Value, 2048); break;
            case "apiKey": key = Text(change.Value, 8192); break;
            case "model": model = Text(change.Value, 256); break;
            case "reuseConversation": reuse = Flag(change.Value); break;
            case "conversationIdleMinutes": idle = Integer(change.Value, 1, 1440); break;
            case "targetLanguage":
                var language = Text(change.Value, 128).Trim();
                if (language.Length == 0) throw new JsonException();
                runtime.SetWidgetTranslationLanguage(widget, language);
                return;
            default: throw new JsonException();
        }
        runtime.ConfigureWidgetTranslation(url, key, model, settings.PromptTemplate, reuse, idle);
    }
}
