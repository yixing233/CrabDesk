using System.Text.Json;
using CrabDesk.Core;

namespace CrabDesk.Runtime;

internal sealed partial class SettingsOrganization
{
    private sealed record AiEdit(string? BaseUrl, string? ApiKey, string? Model, string? CategoryLabels,
        string? CustomPrompt, bool? ReassignExistingItems, bool? WebSearchEnabled, string? WebSearchProvider,
        string? WebSearchEndpoint, string? WebSearchApiKey);
    private sealed record Label(string ItemKey, string LabelText, string Source);
    private sealed record Activity(string ItemKey, string ItemName, string State);
    private sealed record Group(string CategoryName, string[] ItemNames, bool Uncertain);
    private sealed record Message(string Role, string Text, bool IsRunning = false, bool IsError = false)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string TimeText { get; } = DateTime.Now.ToString("HH:mm");
        public Activity[] Activities { get; init; } = [];
        public Group[] ResultGroups { get; init; } = [];
        public string MetricsText { get; init; } = "";
        public string ResultJsonText { get; init; } = "";
    }

    private readonly List<Message> _history = [];
    private readonly Dictionary<string, Label> _labels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Activity> _activities = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _run;
    private AiClassificationPreview? _preview;
    private Guid _previewId;
    private AiClassificationProgress? _progress;
    private string _status = "选择图标后开始分类。";
    private AiClassificationSettings Config => runtime.State.Settings.AiClassification;
    private IReadOnlyList<string> Categories => CrabDeskRuntime.ParseAiCategoryLabels(Config.CategoryLabels);
    internal bool Running => _run is not null;

    private void Invalidate()
    {
        _labels.Clear();
        _preview = null;
        _previewId = Guid.Empty;
    }

    private void ResetAi()
    {
        var pending = _run;
        _run = null;
        pending?.Cancel();
        Invalidate();
        _history.Clear();
        _activities.Clear();
        _progress = null;
        _status = "选择图标后开始分类。";
    }

    private object ReadConfig() => new
    {
        Config.BaseUrl, Config.Model, Config.CategoryLabels, Config.CustomPrompt, Config.ReassignExistingItems,
        HasApiKey = !string.IsNullOrEmpty(Config.ApiKey), Config.WebSearchEnabled, Config.WebSearchEndpoint,
        WebSearchProvider = WebSearchProviderCatalog.ToWire(Config.WebSearchProvider),
        WebSearchHasApiKey = !string.IsNullOrEmpty(Config.WebSearchApiKey),
        ConfiguredProviders = Config.WebSearchApiKeys.Where(entry => !string.IsNullOrEmpty(entry.Value))
            .Select(entry => entry.Key).ToArray()
    };

    private object Configure(AiEdit edit)
    {
        var provider = Config.WebSearchProvider;
        if (edit.WebSearchProvider is not null && !WebSearchProviderCatalog.TryParse(edit.WebSearchProvider, out provider))
            throw new InvalidOperationException("请选择有效的搜索服务。");
        var searchUrl = edit.WebSearchEndpoint?.Trim() ?? Config.WebSearchEndpoint;
        var searchEnabled = edit.WebSearchEnabled ?? Config.WebSearchEnabled;
        if (searchEnabled && WebSearchProviderCatalog.Get(provider).RequiresEndpoint &&
            (!Uri.TryCreate(searchUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("搜索服务需要有效的 HTTPS 地址。");
        var baseUrl = edit.BaseUrl?.Trim() ?? Config.BaseUrl;
        if (baseUrl.Length > 0 && (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0))
            throw new InvalidOperationException("请填写有效的模型接口地址。");
        if (baseUrl != Config.BaseUrl && Config.ApiKey.Length > 0 && string.IsNullOrEmpty(edit.ApiKey))
            throw new InvalidOperationException("更换模型接口地址时请重新输入 API Key。");
        var searchKey = edit.WebSearchApiKey ??
            Config.WebSearchApiKeys.GetValueOrDefault(WebSearchProviderCatalog.ToWire(provider), "");
        runtime.ConfigureAiClassification(baseUrl, edit.ApiKey ?? Config.ApiKey, edit.Model ?? Config.Model,
            edit.CategoryLabels ?? Config.CategoryLabels, edit.CustomPrompt ?? Config.CustomPrompt,
            edit.ReassignExistingItems ?? Config.ReassignExistingItems);
        runtime.ConfigureAiWebSearch(searchEnabled, provider, searchKey, searchUrl);
        if (_preview is not null) _status = "设置已更新，请重新分类。";
        Invalidate();
        return ReadConfig();
    }

    private async Task<object> AiAsync(string method, JsonElement args)
    {
        switch (method)
        {
            case "ai.get": return ReadConfig();
            case "ai.state": return Workbench();
            case "ai.progress":
                return new { Running, Status = _status, Progress = ProgressSnapshot(),
                    Message = Running ? _history[^1] : null };
            case "ai.icons":
                var requested = ReadKeys(args);
                if (requested.Count > 8) throw new JsonException();
                var items = AiClassificationWorkbench.Select(runtime.GetAiClassificationWorkspace(), requested);
                if (items.Count != requested.Count) throw new InvalidOperationException("桌面项目已变化。");
                return await Task.Run(() =>
                {
                    var icons = new Dictionary<string, string>();
                    foreach (var item in items)
                    {
                        var png = SettingsIcons.LoadPng(runtime.IconProvider, item.ParsingName, CancellationToken.None);
                        if (png is { Length: > 0 and <= 32768 })
                            icons[item.ItemKey] = "data:image/png;base64," + Convert.ToBase64String(png);
                    }
                    return icons;
                });
            case "ai.cancel":
                _run?.Cancel();
                return true;
        }
        if (Running) throw new InvalidOperationException("请等待当前分类完成或取消。");
        switch (method)
        {
            case "ai.set":
                return Configure(args.GetProperty("patch").Deserialize<AiEdit>(Strict) ?? throw new JsonException());
            case "ai.test":
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    await runtime.TestAiModelConnectivityAsync(timeout.Token);
                    return new { Ok = true, Message = "连接成功，模型可用。" };
                }
                catch (Exception error)
                {
                    return new { Ok = false, Message = error is OperationCanceledException
                        ? "连接超时，请检查接口配置。" : AiOperationMessages.ToUserMessage(error) };
                }
            case "ai.refresh":
                Invalidate();
                _status = "已刷新桌面项目。";
                return Workbench();
            case "ai.run":
                var workspace = runtime.GetAiClassificationWorkspace();
                var keys = ReadKeys(args);
                if (workspace.WorkspaceRevision != args.GetProperty("workspaceRevision").GetInt64() ||
                    AiClassificationWorkbench.Select(workspace, keys).Count != keys.Count)
                    throw new InvalidOperationException("桌面项目已变化，请刷新后重新选择。");
                if (Categories.Count == 0) throw new InvalidOperationException("请先设置分类标签。");
                Invalidate();
                _activities.Clear();
                _history.Add(new("user", $"请分类选中的 {keys.Count} 个图标。"));
                _status = "正在准备分类";
                _history.Add(new("assistant", _status, IsRunning: true));
                if (_history.Count > 12) _history.RemoveRange(0, _history.Count - 12);
                _run = new CancellationTokenSource();
                _ = ClassifyAsync(workspace, keys, _run);
                return Workbench();
            case "ai.label":
                var preview = RequirePreview(args);
                var key = args.GetProperty("itemKey").GetString()!;
                var label = args.GetProperty("label").GetString() ?? throw new JsonException();
                if (!preview.RequestedItemKeys.Contains(key) || (label.Length > 0 && !Categories.Contains(label)))
                    throw new InvalidOperationException("只能为本次预览中的图标选择已配置的标签。");
                _labels[key] = new(key, label, label.Length == 0 ? "excluded" : "manual");
                _previewId = Guid.NewGuid();
                return Workbench();
            case "ai.apply":
                return await ApplyAsync(RequirePreview(args), ReadKeys(args));
            default: throw new JsonException();
        }
    }

    private static HashSet<string> ReadKeys(JsonElement args)
    {
        var keys = args.GetProperty("itemKeys").Deserialize<string[]>() ?? throw new JsonException();
        var unique = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Length == 0 || unique.Count != keys.Length || keys.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("请重新选择需要分类的图标。");
        return unique;
    }

    private AiClassificationPreview RequirePreview(JsonElement args)
    {
        if (_preview is null || _preview.WorkspaceRevision != runtime.WorkspaceRevision ||
            _previewId != args.GetProperty("previewId").GetGuid())
            throw new InvalidOperationException("预览已过期，请重新分类。");
        return _preview;
    }

    private object? ProgressSnapshot() => _progress is null ? null : new
    {
        _progress.CompletedItems, _progress.TotalItems, Indeterminate = _progress.IsIndeterminate, _progress.Message
    };

    private object Workbench()
    {
        var workspace = runtime.GetAiClassificationWorkspace();
        if (_preview is not null && _preview.WorkspaceRevision != workspace.WorkspaceRevision)
        {
            Invalidate();
            _status = "桌面已变化，请重新分类。";
        }
        return new
        {
            workspace.WorkspaceRevision,
            Items = workspace.Items.Select(item => new { item.ItemKey, item.DisplayName, Kind = Wire(item.Kind) }).ToArray(),
            Labels = _labels.Values.Select(item => new { item.ItemKey, Label = item.LabelText, item.Source }).ToArray(),
            Messages = _history.ToArray(), Running, Status = _status, HasPreview = _preview is not null,
            PreviewId = _previewId, Categories, Progress = ProgressSnapshot()
        };
    }

    private async Task ClassifyAsync(AiClassificationWorkspace workspace, HashSet<string> keys, CancellationTokenSource run)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var progress = new Progress<AiClassificationProgress>(value =>
        {
            if (_run != run) return;
            _progress = value;
            _status = value.Message;
        });
        var activities = new Progress<AiClassificationActivity>(value =>
        {
            if (_run != run || !keys.Contains(value.ItemKey)) return;
            _activities[value.ItemKey] = new(value.ItemKey, value.ItemName, value.Phase switch
            {
                AiClassificationActivityPhase.Analyzing => "running",
                AiClassificationActivityPhase.Classified => "classified",
                _ => "uncertain"
            });
            _history[^1] = _history[^1] with { Activities = _activities.Values.TakeLast(30).ToArray() };
        });
        try
        {
            var preview = await runtime.PreviewAiClassificationAsync(workspace.WorkspaceRevision, keys, progress,
                run.Token, activityProgress: activities);
            run.Token.ThrowIfCancellationRequested();
            if (_run != run) return;
            if (workspace.WorkspaceRevision != runtime.WorkspaceRevision ||
                preview.WorkspaceRevision != workspace.WorkspaceRevision || !keys.SetEquals(preview.RequestedItemKeys))
                throw new InvalidOperationException("桌面状态已变化，请重新预览 AI 整理结果。");
            var names = workspace.Items.ToDictionary(item => item.ItemKey, item => item.DisplayName);
            foreach (var key in keys) _labels[key] = new(key, "", "uncertain");
            foreach (var assignment in preview.Assignments)
                if (keys.Contains(assignment.ItemKey))
                    _labels[assignment.ItemKey] = new(assignment.ItemKey, assignment.Label, "ai");
            var groups = _labels.Values.GroupBy(item => item.LabelText)
                .Select(group => new Group(group.Key.Length == 0 ? "待确认" : group.Key,
                    group.Select(item => names[item.ItemKey]).ToArray(), group.Key.Length == 0)).ToArray();
            _status = $"已生成预览，{preview.Assignments.Count}/{keys.Count} 项获得分类。";
            _history[^1] = _history[^1] with
            {
                Text = _status, IsRunning = false, Activities = _activities.Values.TakeLast(30).ToArray(), ResultGroups = groups,
                MetricsText = $"用时 {timer.Elapsed.TotalSeconds:F1} 秒",
                ResultJsonText = JsonSerializer.Serialize(groups, Strict)
            };
            _preview = preview;
            _previewId = Guid.NewGuid();
        }
        catch (Exception error)
        {
            if (_run != run) return;
            Invalidate();
            _status = AiOperationMessages.ToUserMessage(error);
            _history[^1] = _history[^1] with
            {
                Text = _status, IsRunning = false, IsError = error is not OperationCanceledException,
                Activities = _activities.Values.TakeLast(30).Select(a => a with { State = "stopped" }).ToArray()
            };
        }
        finally
        {
            if (_run == run)
            {
                _run = null;
                _progress = null;
            }
            run.Dispose();
        }
    }

    private async Task<object> ApplyAsync(AiClassificationPreview preview, HashSet<string> selected)
    {
        if (!selected.IsSubsetOf(preview.RequestedItemKeys))
            throw new InvalidOperationException("选择范围已变化，请重新分类。");
        var manual = _labels.Values.Where(item => item.Source == "manual")
            .ToDictionary(item => item.ItemKey, item => item.LabelText);
        var excluded = _labels.Values.Where(item => item.Source == "excluded" || !selected.Contains(item.ItemKey))
            .Select(item => item.ItemKey).ToArray();
        var names = runtime.GetAiClassificationWorkspace().Items.ToDictionary(i => i.ItemKey, i => i.DisplayName);
        var assignments = AiClassificationWorkbench.MergeManualAssignments(preview, manual, Categories, excluded)
            .Select(item => item with { ItemName = names[item.ItemKey] }).ToArray();
        if (assignments.Length == 0) throw new InvalidOperationException("没有可应用的分类结果。");
        var newBoxes = assignments.Select(item => item.Label).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(label => BoxCategoryResolver.Resolve(runtime.State, label) is null).ToArray();
        var result = await runtime.ApplyAiClassificationPreviewAsync(preview with
        {
            Assignments = assignments, NewBoxLabels = newBoxes
        });
        Invalidate();
        _status = $"已整理 {result.Applied} 项，新建 {result.CreatedBoxes} 个盒子。";
        _history.Add(new("system", _status));
        return new { result.Requested, result.Classified, result.Applied, result.CreatedBoxes, result.Unmatched };
    }
}
