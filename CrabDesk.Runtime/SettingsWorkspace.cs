using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

/// <summary>Workspace commands run on the same dispatcher as desktop edits.</summary>
public sealed partial class SettingsWorkspace(CrabDeskRuntime runtime, Func<Task<string?>> pickFolder)
{
    public async Task<SettingsResponseEnvelope> HandleAsync(SettingsRequestEnvelope request)
    {
        try
        {
            var args = request.Params;
            object? result = request.Method switch
            {
                "boxes.list" => runtime.State.Boxes.Select(BoxSummary).ToArray(),
                "boxes.pickFolder" => await pickFolder(),
                "boxes.create" => BoxSummary(runtime.AddBox(Title(args))),
                "boxes.createMapped" => BoxSummary(await runtime.AddMappedFolderBoxAsync(await FolderAsync(args))),
                "widgets.list" => runtime.State.Widgets.Select(WidgetSummary).ToArray(),
                "widgets.monitors" => runtime.Monitors.Select((monitor, index) => new
                {
                    monitor.Id, monitor.IsPrimary,
                    Label = $"显示器 {index + 1}" + (monitor.IsPrimary ? "（主显示器）" : "")
                }).ToArray(),
                "widgets.add" => WidgetSummary(runtime.AddWidget(Choice<DesktopWidgetKind>(Field(args, "kind")))),
                "widgets.update" => UpdateWidget(FindWidget(args), Field(args, "patch")),
                "widgets.remove" => await RemoveWidgetAsync(FindWidget(args)),
                _ => await ChangeBoxAsync(request.Method, args)
            };
            return new() { Id = request.Id, Result = result };
        }
        catch (JsonException)
        {
            return new() { Id = request.Id, Error = new("invalidParams", "设置参数无效，请刷新后重试。") };
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return new() { Id = request.Id, Error = new("workspaceError", error.Message) };
        }
    }

    private static object BoxSummary(DesktopBox box) => new
    {
        box.Id, box.Title, box.MonitorId, box.IsMappedFolder, box.IsSystemBox, box.Bounds,
        MappedFolderPath = box.MappedFolder?.Path,
        MappedFolderReadOnly = box.MappedFolder?.IsReadOnly == true,
        MappedFolderCategoryTabs = box.MappedFolder?.EnableCategoryTabs == true,
        ViewMode = Wire(box.ViewMode), SortMode = Wire(box.SortMode)
    };

    private async Task<object> ChangeBoxAsync(string method, JsonElement args)
    {
        // Resolve the ID after checking the path. The desktop can delete a box while we wait.
        var folder = method == "boxes.updateMapped" ? await FolderAsync(args) : null;
        var id = Id(args);
        var box = runtime.State.Boxes.FirstOrDefault(item => item.Id == id)
            ?? throw new InvalidOperationException("盒子已不存在，请刷新列表。");
        switch (method)
        {
            case "boxes.rename":
                box.Title = Title(args);
                runtime.BoxChanged(box, true);
                break;
            case "boxes.setBounds":
                box.Bounds = Bounds(Field(args, "bounds"), box.Bounds);
                runtime.BoxChanged(box, true);
                break;
            case "boxes.setViewMode":
                runtime.SetBoxViewMode(id, Choice<BoxViewMode>(Field(args, "mode")));
                break;
            case "boxes.setSortMode":
                runtime.SetBoxSortMode(id, Choice<BoxSortMode>(Field(args, "mode")));
                break;
            case "boxes.updateMapped" when box.IsMappedFolder:
                await runtime.UpdateMappedFolderAsync(box, folder!);
                break;
            case "boxes.setMappedReadOnly" when box.IsMappedFolder:
                runtime.SetMappedFolderReadOnly(box, Flag(Field(args, "value")));
                break;
            case "boxes.setMappedCategoryTabs" when box.IsMappedFolder:
                runtime.SetMappedFolderCategoryTabsEnabled(box, Flag(Field(args, "value")));
                break;
            case "boxes.delete":
                runtime.DeleteBox(box);
                return true;
            default:
                throw new JsonException();
        }
        return BoxSummary(box);
    }

    private static async Task<string> FolderAsync(JsonElement args)
    {
        var path = Text(Field(args, "path"), 32767);
        if (!Path.IsPathFullyQualified(path)) throw new JsonException();
        if (!await Task.Run(() => Directory.Exists(path)))
            throw new InvalidOperationException("文件夹已不存在或无法访问。");
        return path;
    }

    private static string Title(JsonElement args)
    {
        var title = Text(Field(args, "title"), 60).Trim();
        return title.Length > 0 ? title : throw new JsonException();
    }

    private static LayoutRect Bounds(JsonElement patch, LayoutRect current)
    {
        if (patch.ValueKind != JsonValueKind.Object) throw new JsonException();
        var fields = new HashSet<string>();
        foreach (var field in patch.EnumerateObject())
        {
            if (!fields.Add(field.Name)) throw new JsonException();
            current = field.Name switch
            {
                "x" => current with { X = Number(field.Value) },
                "y" => current with { Y = Number(field.Value) },
                "width" => current with { Width = Number(field.Value, 1) },
                "height" => current with { Height = Number(field.Value, 1) },
                _ => throw new JsonException()
            };
        }
        return fields.Count > 0 ? current : throw new JsonException();
    }

    private static JsonElement Field(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) ? value : throw new JsonException();

    private static Guid Id(JsonElement args)
    {
        var value = Field(args, "id");
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
            ? id : throw new JsonException();
    }

    private static string Text(JsonElement value, int maxLength)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text || text.Length > maxLength)
            throw new JsonException();
        return text;
    }

    private static bool Flag(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new JsonException()
    };

    private static double Number(JsonElement value, double min = double.MinValue, double max = double.MaxValue) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && number >= min && number <= max
            ? number : throw new JsonException();

    private static int Integer(JsonElement value, int min, int max) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= min && number <= max
            ? number : throw new JsonException();

    private static string Wire<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static T Choice<T>(JsonElement value) where T : struct, Enum
    {
        var name = Text(value, 64);
        foreach (var choice in Enum.GetValues<T>())
            if (Wire(choice) == name) return choice;
        throw new JsonException();
    }
}
