using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Native;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.WinUI.Tests;

public sealed class SettingsWorkspaceTests : IDisposable
{
    // Leave the Explorer session, global hooks and desktop surfaces detached.
    private readonly CrabDeskRuntime _runtime = (CrabDeskRuntime)RuntimeHelpers.GetUninitializedObject(typeof(CrabDeskRuntime));
    internal CrabDeskRuntime Runtime => _runtime;
    private readonly RuntimeTimer _timer = new(TimeSpan.FromHours(1), false, _ => { }, () => { });
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly MappedFolderProvider _folders = new();
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CrabDesk.WorkspaceTest.");
    private readonly SettingsWorkspace _workspace;
    private readonly AiOrganizationOperationGate _aiGate = new();
    private readonly ModelHandler _model = new();
    private readonly AiClassificationService _classification;
    private readonly SettingsOrganization _organization;

    private sealed class ModelHandler : HttpMessageHandler
    {
        public bool Delay { get; set; }
        public bool Fail { get; set; }
        public TaskCompletionSource? Release { get; set; }
        public string Request { get; private set; } = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (Delay) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (Release is { } release) await release.Task.WaitAsync(cancellationToken);
            if (Fail) return new(System.Net.HttpStatusCode.Unauthorized);
            var content = JsonSerializer.Serialize(new { items = new[] { new { id = "0", label = "Work" } } });
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } }),
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    public SettingsWorkspaceTests()
    {
        void Set(string field, object value) => typeof(CrabDeskRuntime)
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_runtime, value);
        Set("<State>k__BackingField", new CrabDeskState());
        Set("_desktopHost", new DesktopHostService());
        Set("<Items>k__BackingField", Array.Empty<DesktopItemRef>());
        Set("_allDesktopItems", Array.Empty<DesktopItemRef>());
        Set("_lastOrganizationCreatedBoxes", new HashSet<Guid>());
        Set("_organizationRuleEngine", new OrganizationRuleEngine());
        Set("_aiOrganizationGate", _aiGate);
        _classification = new AiClassificationService(new HttpClient(_model));
        Set("_aiClassificationService", _classification);
        _organization = new SettingsOrganization(_runtime);
        Set("_layoutStore", new JsonLayoutStore(_root.FullName));
        Set("<LastUpdateCheck>k__BackingField", new UpdateCheckResult(UpdateCheckStatus.NotChecked, "1.0"));
        Set("_hotkeyService", new WidgetCenterRuntimeTests.FakeHotkeys());
        Set("_hotkeyStatuses", new Dictionary<HotkeyAction, HotkeyRegistrationStatus>());
        Set("<Monitors>k__BackingField", new[] { Monitor("first", 1), Monitor("second", 1.5) });
        Set("_saveTimer", _timer);
        Set("_mappedFolderProvider", _folders);
        Set("_mappedRefreshLock", _refreshLock);
        Set("_mappedFolderSnapshots", new Dictionary<Guid, MappedFolderSnapshot>());
        Set("_widgetRequests", new Dictionary<Guid, CancellationTokenSource>());
        Set("_weatherRetryAt", new Dictionary<Guid, DateTimeOffset>());
        _workspace = new SettingsWorkspace(_runtime, () => Task.FromResult<string?>(_root.FullName));
    }

    private static MonitorLayout Monitor(string id, double scale) => new()
    {
        Id = id, DeviceName = id, DpiScale = scale, IsPrimary = scale == 1,
        Bounds = new(0, 0, 1280, 800), WorkArea = new(0, 0, 1280, 760),
        PixelBounds = new(0, 0, 1280 * scale, 800 * scale), PixelWorkArea = new(0, 0, 1280 * scale, 760 * scale)
    };

    private Task<SettingsResponseEnvelope> Send(string method, object args) => _workspace.HandleAsync(new()
    {
        Method = method, Params = JsonSerializer.SerializeToElement(args, SettingsProtocolJson.Options)
    });

    private async Task<JsonElement> Call(string method, object? args = null)
    {
        var response = await Send(method, args ?? new { });
        Assert.Null(response.Error);
        return JsonSerializer.SerializeToElement(response.Result, SettingsProtocolJson.Options);
    }

    [Fact]
    public async Task FileShelfIsFloatingOnlyAndHidingItKeepsTheSameFiles()
    {
        _runtime.State.Settings.WidgetCenter.Enabled = true;
        var created = await Call("widgets.add", new { kind = "fileShelf" });
        var widget = Assert.Single(_runtime.State.Widgets);
        var id = widget.Id;
        Assert.Equal("floating", created.GetProperty("placement").GetString());
        Assert.True(widget.FileShelfFloating.Enabled);
        Assert.Throws<InvalidOperationException>(() => _runtime.AddWidgetToCenter(DesktopWidgetKind.FileShelf));
        Assert.NotNull((await Send("widgets.update", new { id, patch = new { placement = "desktop" } })).Error);
        Assert.NotNull((await Send("widgets.update", new { id, patch = new { placement = "center" } })).Error);
        Assert.NotNull((await Send("widgets.update", new { id, patch = new { size = "large" } })).Error);
        var item = new WidgetFileShelfItem { OriginalPath = "example.txt" };
        widget.FileShelfItems.Add(item);
        foreach (var floatingEnabled in new[] { false, true })
        {
            await Call("widgets.update", new { id, patch = new { fileShelf = new { floatingEnabled } } });
            Assert.Equal(floatingEnabled, widget.FileShelfFloating.Enabled);
            Assert.Equal(WidgetPlacement.Floating, widget.Placement);
            Assert.Same(item, Assert.Single(widget.FileShelfItems));
            Assert.Same(widget, Assert.Single(_runtime.State.Widgets));
        }
    }

    [Fact]
    public async Task RulesRetainBuiltInIdentityAndValidateOrderAndPreviewBeforeApplying()
    {
        PrepareDesktop();
        var box = _runtime.State.Boxes[0];
        var rule = new OrganizationRule { Title = "Documents", BuiltInId = "test", TargetBoxId = box.Id, TargetBoxIsExplicit = true };
        _runtime.State.OrganizationRules.Add(rule);
        await Organize("organization.set", new { patch = new { enabled = true, runOnStartup = false } });
        var saved = await Organize("organization.save", new { rule = new
        {
            rule.Id, title = "Work", enabled = true, priority = 10, itemKinds = new[] { "file" }, namePattern = "*",
            extensions = Array.Empty<string>(), action = "assignToBox", targetBoxId = box.Id
        } });
        Assert.Equal("test", rule.BuiltInId);
        Assert.True(rule.TargetBoxIsExplicit);
        Assert.Equal("assignToBox", saved.GetProperty("action").GetString());
        var copy = (await Organize("organization.duplicate", new { rule.Id })).GetProperty("id").GetGuid();
        await Organize("organization.reorder", new { orderedIds = new[] { copy, copy } }, rejected: true);
        Assert.Equal(rule.Id, _runtime.State.OrganizationRules[0].Id);
        await Organize("organization.reorder", new { orderedIds = new[] { copy, rule.Id } });
        Assert.Equal(copy, _runtime.State.OrganizationRules[0].Id);
        await Organize("organization.delete", new { ids = new[] { copy, Guid.NewGuid() } }, rejected: true);
        Assert.Equal(2, _runtime.State.OrganizationRules.Count);
        await Organize("organization.delete", new { ids = new[] { copy } });
        var preview = await Organize("organization.preview");
        Assert.Equal(2, preview.GetProperty("decisions").GetArrayLength());
        rule.Title = "Changed";
        await Organize("organization.apply", new { previewId = preview.GetProperty("previewId") }, rejected: true);
        Assert.Empty(_runtime.State.Assignments);
        var next = await Organize("organization.preview");
        var confirmation = new { previewId = next.GetProperty("previewId") };
        var applied = await Organize("organization.apply", confirmation);
        Assert.Equal(2, applied.GetProperty("assigned").GetInt32());
        await Organize("organization.apply", confirmation, rejected: true);
        await Organize("organization.undo");
        Assert.Empty(_runtime.State.Assignments);
    }

    private void PrepareDesktop()
    {
        var items = new[] { "Report", "Photo" }.Select(name => new DesktopItemRef
        {
            Key = new("path", "private-" + name), DisplayName = name,
            ParsingName = "local-only-" + name, Kind = DesktopItemKind.File
        }).ToArray();
        typeof(CrabDeskRuntime).GetProperty("Items")!.SetValue(_runtime, items);
        _runtime.State.Boxes.Add(new DesktopBox { Title = "Work" });
        _runtime.State.Boxes.Add(new DesktopBox { Title = "Other" });
        var settings = _runtime.State.Settings.AiClassification;
        settings.BaseUrl = "https://example.invalid/v1";
        settings.ApiKey = "test-key";
        settings.Model = "test-model";
        settings.CategoryLabels = "Work, Other";
    }

    private async Task<JsonElement> Organize(string method, object? args = null, bool rejected = false)
    {
        var response = await _organization.HandleAsync(new()
        {
            Method = method, Params = JsonSerializer.SerializeToElement(args ?? new { }, SettingsProtocolJson.Options)
        });
        if (rejected) Assert.NotNull(response.Error);
        else Assert.Null(response.Error);
        return JsonSerializer.SerializeToElement(response.Result, SettingsProtocolJson.Options);
    }

    private async Task<JsonElement> WaitForClassification()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            var state = await Organize("ai.state");
            if (!state.GetProperty("running").GetBoolean()) return state;
            await Task.Delay(20, timeout.Token);
        }
    }

    [Fact]
    public async Task AiCancellationFailureAndRetryKeepHistoryAndApplyOnlyReviewedKeys()
    {
        PrepareDesktop();
        var keys = _runtime.Items.Select(item => item.Key.ToString()).ToArray();
        var request = new { workspaceRevision = _runtime.WorkspaceRevision, itemKeys = keys };
        await Organize("ai.run", new { workspaceRevision = -1, itemKeys = keys }, rejected: true);
        await Organize("ai.run", new { request.workspaceRevision, itemKeys = new[] { "invalid" } }, rejected: true);
        _model.Delay = true;
        Assert.True((await Organize("ai.run", request)).GetProperty("running").GetBoolean());
        await Organize("ai.run", request, rejected: true);
        await Organize("ai.cancel");
        var cancelled = await WaitForClassification();
        Assert.False(cancelled.GetProperty("hasPreview").GetBoolean());
        Assert.Contains("取消", cancelled.GetProperty("status").GetString());
        _model.Delay = false;
        _model.Fail = true;
        await Organize("ai.run", request);
        var failed = await WaitForClassification();
        Assert.True(failed.GetProperty("messages")[3].GetProperty("isError").GetBoolean());
        Assert.Empty(_runtime.State.Assignments);
        _model.Fail = false;
        await Organize("ai.run", request);
        var completed = await WaitForClassification();
        Assert.True(completed.GetProperty("hasPreview").GetBoolean(), completed.GetProperty("status").GetString());
        Assert.Equal(6, completed.GetProperty("messages").GetArrayLength());
        Assert.DoesNotContain("private-", _model.Request);
        Assert.DoesNotContain("local-only", _model.Request);
        var previewId = completed.GetProperty("previewId").GetGuid();
        await Organize("ai.label", new { previewId, itemKey = keys[1], label = "Unknown" }, rejected: true);
        var edited = await Organize("ai.label", new { previewId, itemKey = keys[1], label = "Other" });
        await Organize("ai.apply", new { previewId, itemKeys = keys }, rejected: true);
        var finalId = edited.GetProperty("previewId").GetGuid();
        await Organize("ai.apply", new { previewId = finalId, itemKeys = new[] { "unknown" } }, rejected: true);
        await Organize("ai.apply", new { previewId = finalId, itemKeys = new[] { keys[1] } });
        Assert.Equal(_runtime.State.Boxes[1].Id, Assert.Single(_runtime.State.Assignments).Value);
        Assert.False(_runtime.State.Assignments.ContainsKey(keys[0]));
        await Organize("organization.undo");
        Assert.Empty(_runtime.State.Assignments);
    }

    [Fact]
    public async Task AiRejectsLateResultsAndDisconnectCancelsPendingWork()
    {
        PrepareDesktop();
        var keys = _runtime.Items.Select(item => item.Key.ToString()).ToArray();
        _model.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Organize("ai.run", new { workspaceRevision = _runtime.WorkspaceRevision, itemKeys = keys });
        Assert.True((await Organize("ai.progress")).GetProperty("running").GetBoolean());
        await Call("boxes.create", new { title = "Changed" });
        _model.Release.SetResult();
        var stale = await WaitForClassification();
        Assert.False(stale.GetProperty("hasPreview").GetBoolean());
        Assert.Contains("变化", stale.GetProperty("status").GetString());
        Assert.Empty(_runtime.State.Assignments);
        _model.Delay = true;
        await Organize("ai.run", new { workspaceRevision = _runtime.WorkspaceRevision, itemKeys = keys });
        _organization.Disconnect();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (_aiGate.IsRunning) await Task.Delay(20, timeout.Token);
        var next = await Organize("ai.state");
        Assert.Empty(next.GetProperty("messages").EnumerateArray());
        Assert.False(next.GetProperty("running").GetBoolean());
        await Organize("ai.icons", new { itemKeys = new[] { "outside-workspace" } }, rejected: true);
    }

    [Fact]
    public async Task AiConfigDoesNotEchoOrTransferProviderKeys()
    {
        PrepareDesktop();
        var settings = _runtime.State.Settings.AiClassification;
        settings.WebSearchApiKey = "provider-one";
        var snapshot = await Organize("ai.get");
        Assert.DoesNotContain("test-key", snapshot.GetRawText());
        Assert.DoesNotContain("provider-one", snapshot.GetRawText());
        await Organize("ai.set", new { patch = new { baseUrl = "https://other.invalid" } }, rejected: true);
        await Organize("ai.set", new { patch = new { webSearchProvider = "brave", webSearchApiKey = "provider-two" } });
        Assert.Equal("provider-two", settings.WebSearchApiKey);
        var next = await Organize("ai.set", new { patch = new { webSearchProvider = "tavily" } });
        Assert.Equal("provider-one", settings.WebSearchApiKey);
        Assert.DoesNotContain("provider-two", next.GetRawText());
        Assert.Equal("test-key", settings.ApiKey);
    }

    [Fact]
    public async Task MaintenanceSettingsRoundTripThroughRuntimeAndTemporaryBackup()
    {
        var adapter = new SettingsRuntime(_runtime, () => new(false, []), _ => { });
        var commands = new SettingsCommandHandler(() => _runtime.State.Settings, _ => { }, "test", adapter);
        async Task Apply(string method, object patch)
        {
            var response = await commands.HandleAsync(new()
            {
                Method = method, Params = JsonSerializer.SerializeToElement(new { patch, expectedRevision = commands.Snapshot().Revision })
            });
            Assert.Null(response.Error);
        }
        await Apply("settings.setHotkeys", new { showDesktop = new { enabled = true, modifiers = new[] { "control", "shift" }, key = "F7" } });
        Assert.Equal(HotkeyRegistrationStatus.Registered, _runtime.GetHotkeyStatus(HotkeyAction.ShowDesktop));
        await Apply("settings.setUpdates", new { checkOnStartup = false });
        await Apply("settings.setBackup", new { intervalHours = 17, retentionDays = 32, dailyBackup = true });
        var service = new JsonBackupService(_runtime.BackupDirectory);
        var entry = await service.CreateAsync(_runtime.State);
        var restored = (await service.LoadDocumentAsync(entry.Path)).State.Settings;
        Assert.Equal(HotkeyKey.F7, restored.Hotkeys.ShowDesktop.Key);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, restored.Hotkeys.ShowDesktop.Modifiers);
        Assert.False(restored.Updates.CheckOnStartup);
        Assert.Equal(17, restored.Backup.IntervalHours);
        Assert.Equal(32, restored.Backup.RetentionDays);
        var before = _runtime.State;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _runtime.RestoreBackupAsync(entry.Path, new CancellationToken(true)));
        Assert.Same(before, _runtime.State);
        Assert.Single(await service.GetBackupsAsync());
    }

    [Fact]
    public async Task BackupPreviewIsChunkedAndBoundToTheCurrentList()
    {
        var host = new SettingsMaintenance(_runtime, () => IntPtr.Zero);
        var service = new JsonBackupService(_runtime.BackupDirectory);
        var image = new byte[500_000];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(image, 0);
        image[^1] = 255;
        var entry = await service.CreateAsync(_runtime.State, new DesktopBackupCapture([], "", image, true));
        Task<SettingsResponseEnvelope> Read(int offset) => host.HandleAsync(new()
        {
            Method = "backup.preview", Params = JsonSerializer.SerializeToElement(new { path = entry.Path, offset })
        });
        Assert.NotNull((await Read(0)).Error);
        Assert.Null((await host.HandleAsync(new() { Method = "backup.list" })).Error);
        Assert.NotNull((await Read(1)).Error);
        using var received = new MemoryStream();
        while (received.Length < image.Length)
        {
            var response = await Read((int)received.Length);
            Assert.Null(response.Error);
            Assert.True(JsonSerializer.SerializeToUtf8Bytes(response, SettingsProtocolJson.Options).Length < SettingsFrameCodec.MaxFrameBytes);
            var chunk = JsonSerializer.SerializeToElement(response.Result, SettingsProtocolJson.Options);
            var data = chunk.GetProperty("data").GetString()!;
            received.Write(Convert.FromBase64String(data.Replace('-', '+').Replace('_', '/')));
            Assert.Equal(received.Length, chunk.GetProperty("next").GetInt64());
        }
        Assert.Equal(image, received.ToArray());
        File.SetLastWriteTimeUtc(entry.DesktopPreviewPath, DateTime.UtcNow.AddMinutes(-5));
        Assert.NotNull((await Read(0)).Error);
    }

    [Fact]
    public async Task BackupCommandsRequireCurrentListAndUnchangedFile()
    {
        var host = new SettingsMaintenance(_runtime, () => IntPtr.Zero);
        Task<SettingsResponseEnvelope> Request(string method, object? args = null) =>
            host.HandleAsync(new() { Method = method, Params = JsonSerializer.SerializeToElement(args ?? new { }) });
        var about = await Request("about.get");
        Assert.Null(about.Error);
        Assert.Equal(_root.FullName, JsonSerializer.SerializeToElement(about.Result, SettingsProtocolJson.Options)
            .GetProperty("configDirectory").GetString());
        Assert.NotNull((await Request("about.install", new { id = Guid.NewGuid(), confirmPreview = true })).Error);
        Assert.NotNull((await Request("about.download", new { version = "stale" })).Error);
        var service = new JsonBackupService(_runtime.BackupDirectory);
        var entry = await service.CreateAsync(_runtime.State);
        var path = new { path = entry.Path };
        Assert.NotNull((await Request("backup.delete", path)).Error);
        var list = await Request("backup.list");
        Assert.Null(list.Error);
        Assert.Equal(entry.FileName, JsonSerializer.SerializeToElement(list.Result, SettingsProtocolJson.Options)
            .GetProperty("entries")[0].GetProperty("fileName").GetString());
        File.SetLastWriteTimeUtc(entry.Path, DateTime.UtcNow.AddMinutes(-5));
        Assert.NotNull((await Request("backup.delete", path)).Error);
        Assert.NotNull((await Request("backup.restore", path)).Error);
        Assert.True(File.Exists(entry.Path));
        Assert.Null((await Request("backup.list")).Error);
        host.Disconnect();
        Assert.NotNull((await Request("backup.delete", path)).Error);
        Assert.Null((await Request("backup.list")).Error);
        Assert.Null((await Request("backup.delete", path)).Error);
        Assert.False(File.Exists(entry.Path));
    }

    [Fact]
    public async Task BackupListPaginatesByEncodedBytesAndKeepsOversizedRecords()
    {
        var host = new SettingsMaintenance(_runtime, () => IntPtr.Zero);
        var service = new JsonBackupService(_runtime.BackupDirectory);
        var bounds = new LayoutRect(0, 0, 120, 240);
        for (var i = 0; i < 3; i++)
        {
            var title = new string('中', i == 2 ? 200000 : 98000);
            var box = new LayoutBackupBoxSnapshot(title, bounds, "#80123456", "#124578", false);
            var document = new LayoutBackupDocument(_runtime.State, new LayoutBackupSnapshot(bounds, [box]));
            await File.WriteAllTextAsync(Path.Combine(service.BackupDirectory, $"{i}.crabdesk.json"),
                JsonSerializer.Serialize(document));
        }

        var entries = new List<JsonElement>();
        var index = 0;
        var id = Guid.Empty;
        while (true)
        {
            var response = await host.HandleAsync(new()
            {
                Method = index == 0 ? "backup.list" : "backup.more",
                Params = JsonSerializer.SerializeToElement(new { id, index })
            });
            Assert.Null(response.Error);
            var wire = JsonSerializer.SerializeToUtf8Bytes(response, SettingsProtocolJson.Options);
            Assert.InRange(wire.Length, 1, SettingsFrameCodec.MaxFrameBytes);
            var page = JsonSerializer.Deserialize<JsonElement>(wire).GetProperty("result");
            entries.AddRange(page.GetProperty("entries").EnumerateArray());
            if (!page.GetProperty("hasMore").GetBoolean()) break;
            id = page.GetProperty("id").GetGuid();
            Assert.True(++index < 3);
        }
        Assert.True(index > 0);
        Assert.Equal(3, entries.Count);
        var previews = entries.Select(item => item.GetProperty("snapshot")).ToArray();
        Assert.Single(previews.Where(item => item.GetProperty("previewOmitted").GetBoolean()));
        var preview = previews.First(item => !item.GetProperty("previewOmitted").GetBoolean());
        Assert.Equal("#12345680", preview.GetProperty("boxes")[0].GetProperty("background").GetString());
    }

    [Fact]
    public async Task CancellationIsEffectiveOnlyBeforeLayoutApplication()
    {
        static string Status(SettingsOperation operation) => JsonSerializer.SerializeToElement(
            operation.Snapshot(), SettingsProtocolJson.Options).GetProperty("status").GetString()!;
        var first = new SettingsOperation("read");
        var work = first.RunAsync(async current =>
        {
            await Task.Delay(Timeout.Infinite, current.Token);
            return true;
        });
        first.Cancel();
        await work;
        Assert.Equal("cancelled", Status(first));
        var second = new SettingsOperation("read");
        await second.RunAsync(current =>
        {
            current.BeginApply();
            current.Cancel();
            return Task.FromResult<object>(true);
        });
        Assert.Equal("completed", Status(second));
    }

    [Fact]
    public async Task BoxUpdatesAreScopedToIdAndMappedFilesSurviveRemoval()
    {
        var original = await Call("boxes.create", new { title = "Original" });
        var id = original.GetProperty("id").GetGuid();
        var path = (await Call("boxes.pickFolder")).GetString()!;
        var mapped = await Call("boxes.createMapped", new { path });
        var mappedId = mapped.GetProperty("id").GetGuid();
        var folder = _root.CreateSubdirectory("mapped");
        var file = Path.Combine(folder.FullName, "item.txt");
        await File.WriteAllTextAsync(file, "preserved");
        await Call("boxes.updateMapped", new { id = mappedId, path = folder.FullName });
        await Call("boxes.setMappedReadOnly", new { id = mappedId, value = true });
        await Call("boxes.setMappedCategoryTabs", new { id = mappedId, value = true });
        await Call("boxes.rename", new { id, title = " Renamed " });
        await Call("boxes.setViewMode", new { id, mode = "list" });
        await Call("boxes.setSortMode", new { id, mode = "modified" });
        var result = await Call("boxes.setBounds", new { id, bounds = new { x = -20, y = 12, width = 300, height = 310 } });
        Assert.Equal(0, result.GetProperty("bounds").GetProperty("x").GetDouble());
        Assert.Equal("Renamed", result.GetProperty("title").GetString());
        Assert.Equal("modified", result.GetProperty("sortMode").GetString());
        Assert.Equal("list", result.GetProperty("viewMode").GetString());
        await Call("boxes.setBounds", new { id, bounds = new { width = 350 } });
        var resized = await Call("boxes.setBounds", new { id, bounds = new { height = 400 } });
        Assert.Equal(350, resized.GetProperty("bounds").GetProperty("width").GetDouble());
        Assert.Equal(400, resized.GetProperty("bounds").GetProperty("height").GetDouble());
        var other = (await Call("boxes.list")).EnumerateArray().Single(box => box.GetProperty("id").GetGuid() == mappedId);
        Assert.Equal("grid", other.GetProperty("viewMode").GetString());
        Assert.Equal(folder.FullName, other.GetProperty("mappedFolderPath").GetString());
        Assert.True(other.GetProperty("mappedFolderReadOnly").GetBoolean());
        Assert.True(other.GetProperty("mappedFolderCategoryTabs").GetBoolean());
        await Call("boxes.delete", new { id = mappedId });
        Assert.Equal("preserved", await File.ReadAllTextAsync(file));
        Assert.NotNull((await Send("boxes.delete", new { id = mappedId })).Error);
        Assert.Equal(id, Assert.Single(_runtime.State.Boxes).Id);
    }

    [Fact]
    public async Task TodoEditsKeepConcurrentTasksAndDatesAcrossMonitorChangesAndReload()
    {
        var state = _runtime.State;
        state.Settings.WidgetCenter.Enabled = true;
        var created = await Call("widgets.add", new { kind = "todo" });
        var id = created.GetProperty("id").GetGuid();
        var widget = Assert.Single(state.Widgets);
        var updated = await Call("widgets.update", new { id, patch = new { task = new { add = "one" } } });
        var taskId = updated.GetProperty("tasks")[0].GetProperty("id").GetGuid();
        var date = new DateOnly(2026, 12, 17);
        _runtime.SetWidgetTaskDates(widget, taskId, date, date);
        _runtime.SaveWidgetTask(widget, null, "from desktop");
        await Call("widgets.update", new { id, patch = new { task = new { complete = new { id = taskId, isCompleted = true } } } });
        await Call("widgets.update", new { id, patch = new { size = "custom" } });
        await Call("widgets.update", new { id, patch = new { bounds = new { width = 330 } } });
        await Call("widgets.update", new { id, patch = new { bounds = new { height = 250 } } });
        await Call("widgets.update", new { id, patch = new { monitorId = "second" } });
        var bounds = widget.Bounds;
        await Call("widgets.update", new { id, patch = new { placement = "center" } });
        Assert.Equal(WidgetPlacement.Center, widget.Placement);
        Assert.Equal(bounds, widget.Bounds);
        await Call("widgets.update", new { id, patch = new { placement = "desktop" } });
        Assert.Equal(WidgetPlacement.Desktop, widget.Placement);
        Assert.Equal(bounds, widget.Bounds);
        var changes = new SettingsRuntime(_runtime, () => new(true, []), _ => { });
        await changes.ApplyAsync(new SettingsPatch.WidgetAppearance(null, null, 12, new(false, "#123456", 55, 70)));
        var store = new JsonLayoutStore(_root.FullName);
        await store.SaveAsync(state);
        var saved = await store.LoadAsync();
        var restored = Assert.Single(saved.Widgets);
        Assert.Equal("second", restored.MonitorId);
        Assert.Equal(330, restored.Bounds.Width);
        Assert.Equal(2, restored.Tasks.Count);
        Assert.True(restored.Tasks.Single(task => task.Id == taskId).IsCompleted);
        Assert.Equal(date, restored.Tasks.Single(task => task.Id == taskId).EndDate);
        Assert.Equal(0.55, saved.Settings.Appearance.WidgetAcrylic.BackgroundOpacity);
        Assert.Equal(12, saved.Settings.Appearance.WidgetCornerRadius);
        await Call("widgets.remove", new { id });
        Assert.Empty(state.Widgets);
    }

    [Fact]
    public async Task InvalidWidgetChangesAreAtomicAndTranslationCredentialsStayOutOfSnapshots()
    {
        var widget = new DesktopWidget { Kind = DesktopWidgetKind.Translation, Title = "Original" };
        _runtime.State.Widgets.Add(widget);
        _runtime.State.Settings.WidgetTranslation.ApiKey = "test-only-sentinel";
        var id = widget.Id;
        var rejected = await Send("widgets.update", new { id, patch = new { title = "Edited", isLocked = true } });
        Assert.Equal("invalidParams", rejected.Error?.Code);
        Assert.Equal("Original", widget.Title);
        Assert.False(widget.IsLocked);
        Assert.NotNull((await Send("widgets.update", new { id, patch = new { size = "small" } })).Error);
        var list = await Call("widgets.list");
        Assert.True(list[0].GetProperty("translation").GetProperty("hasApiKey").GetBoolean());
        Assert.DoesNotContain("test-only-sentinel", list.GetRawText());
    }

    public void Dispose()
    {
        _organization.Disconnect();
        _aiGate.Dispose();
        _classification.Dispose();
        _model.Dispose();
        _timer.Dispose();
        _folders.Dispose();
        _refreshLock.Dispose();
        _root.Delete(recursive: true);
    }
}
