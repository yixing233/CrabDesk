using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Tests;

public sealed class SettingsProtocolTests
{
    [Fact]
    public void HelloReturnsProtocolVersionSessionAndRoutes()
    {
        var host = new Host("session-abc");

        var response = host.Handler.Handle(Request("1", "hello", new { protocolVersions = new[] { 1 } }));

        Assert.Null(response.Error);
        var result = Assert.IsType<HelloResult>(response.Result);
        Assert.Equal(1, result.ProtocolVersion);
        Assert.Equal("session-abc", result.SessionId);
        Assert.Equal(new[] { "general", "hotkeys", "desktop-icons", "appearance", "widgets",
            "boxes", "organization", "file-shelf", "backup", "about", "ai" }, result.Routes);
        Assert.True(result.Capabilities.AcrylicSupported);
        Assert.Contains("Arial", result.Capabilities.FontFamilies);
        Assert.Contains(result.Capabilities.WebSearchProviders, item => item.Id == "tavily");
    }

    [Fact]
    public void HelloRejectsAnUnsupportedProtocolVersion()
    {
        var host = new Host();

        var response = host.Handler.Handle(Request("1", "hello", new { protocolVersions = new[] { 2 } }));

        Assert.Equal("protocolVersionUnsupported", response.Error!.Code);
        Assert.Null(response.Result);
    }

    [Fact]
    public void SettingsGetReturnsTheFirstBatchSnapshot()
    {
        var host = new Host();

        var snapshot = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("2", "settings.get")).Result);

        Assert.Equal(1, snapshot.Revision);
        Assert.Equal("system", snapshot.General.ThemeMode);
        Assert.False(snapshot.General.LaunchToTray);
        Assert.False(snapshot.Appearance.IconSkinEnabled);
        Assert.Equal("flat", snapshot.Appearance.IconSkinStyle);
        Assert.True(snapshot.Appearance.ShowShortcutArrow);
    }

    [Fact]
    public void SetIconSkinStyleAppliesTheValueAndBumpsRevision()
    {
        var host = new Host();
        host.Handler.Handle(Request("2", "settings.get"));

        var response = host.Handler.Handle(Request("3", "appearance.setIconSkinStyle",
            new { style = "gradient", expectedRevision = 1L }));

        Assert.Null(response.Error);
        var result = Assert.IsType<SetIconSkinStyleResult>(response.Result);
        Assert.Equal(2, result.Revision);
        Assert.Equal("gradient", result.IconSkinStyle);
        Assert.Equal(new[] { IconSkinStyle.Gradient }, host.AppliedStyles);
    }

    [Fact]
    public void InvalidStyleIsRejectedWithoutCallingTheSetter()
    {
        var host = new Host();

        var response = host.Handler.Handle(Request("3", "appearance.setIconSkinStyle", new { style = "neon" }));

        Assert.Equal("invalidParams", response.Error!.Code);
        Assert.Empty(host.AppliedStyles);
        Assert.Equal(IconSkinStyle.Flat, host.Settings.Appearance.IconSkinStyle);
    }

    [Fact]
    public void MissingParametersAreRejectedWithoutCallingTheSetter()
    {
        var host = new Host();

        var response = host.Handler.Handle(Request("3", "appearance.setIconSkinStyle"));

        Assert.Equal("invalidParams", response.Error!.Code);
        Assert.Empty(host.AppliedStyles);
    }

    [Fact]
    public void StaleExpectedRevisionConflictsAndReportsTheCurrentRevision()
    {
        var host = new Host();
        host.Handler.Handle(Request("2", "settings.get"));

        var response = host.Handler.Handle(Request("3", "appearance.setIconSkinStyle",
            new { style = "gradient", expectedRevision = 7L }));

        Assert.Equal("revisionConflict", response.Error!.Code);
        Assert.Equal(1L, response.Error.Revision);
        Assert.Empty(host.AppliedStyles);
    }

    [Fact]
    public void ReapplyingTheSameStyleDoesNotBumpRevision()
    {
        var host = new Host();
        host.Handler.Handle(Request("2", "settings.get"));

        var result = Assert.IsType<SetIconSkinStyleResult>(
            host.Handler.Handle(Request("3", "appearance.setIconSkinStyle", new { style = "flat" })).Result);

        Assert.Equal(1, result.Revision);
        Assert.Equal("flat", result.IconSkinStyle);
    }

    [Fact]
    public void ChangeFromAnotherEntryPointIsVisibleAndBumpsRevision()
    {
        var host = new Host();
        var first = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("2", "settings.get")).Result);

        // Simulates the legacy settings page changing the same value.
        host.Settings.Appearance.IconSkinStyle = IconSkinStyle.Gradient;

        var second = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("3", "settings.get")).Result);

        Assert.Equal(first.Revision + 1, second.Revision);
        Assert.Equal("gradient", second.Appearance.IconSkinStyle);
    }

    [Fact]
    public void UnrelatedSettingsChangesDoNotBumpRevision()
    {
        var host = new Host();
        var first = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("2", "settings.get")).Result);

        host.Settings.Language = "en-US";

        var second = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("3", "settings.get")).Result);

        Assert.Equal(first.Revision, second.Revision);
    }

    [Fact]
    public void HotkeysBackupAndUpdatesTrackExternalChangesWithoutSpuriousRevisions()
    {
        var host = new Host();
        var initial = host.Handler.Snapshot();
        var keys = host.Settings.Hotkeys.ShowDesktop;
        keys.Enabled = true;
        keys.Key = HotkeyKey.F12;
        keys.Modifiers = HotkeyModifiers.Alt | HotkeyModifiers.Control;
        host.Settings.WidgetCenter.Enabled = true;
        var shortcuts = host.Handler.Snapshot();
        Assert.Equal(initial.Revision + 1, shortcuts.Revision);
        Assert.True(shortcuts.Hotkeys.WidgetCenterAvailable);
        var binding = JsonSerializer.SerializeToElement(shortcuts.Hotkeys.ShowDesktop, SettingsProtocolJson.Options);
        Assert.Equal("F12", binding.GetProperty("key").GetString());
        Assert.Equal(new[] { "control", "alt" }, binding.GetProperty("modifiers").EnumerateArray().Select(item => item.GetString()));
        Assert.False(binding.TryGetProperty("flags", out _));
        Assert.Equal(shortcuts, host.Handler.Snapshot());
        host.Settings.Backup.DailyBackup = !initial.Backup.DailyBackup;
        Assert.Equal(initial.Revision + 2, host.Handler.Snapshot().Revision);
        host.Settings.Updates.CheckOnStartup = !initial.Updates.CheckOnStartup;
        Assert.Equal(initial.Revision + 3, host.Handler.Snapshot().Revision);
    }

    [Fact]
    public void ReplacingTheSettingsObjectIsObservedOnTheNextRead()
    {
        var host = new Host();
        host.Handler.Handle(Request("2", "settings.get"));

        host.Settings = new AppSettings
        {
            ThemeMode = ApplicationThemeMode.Dark,
            DesktopBehavior = new DesktopBehaviorSettings { LaunchToTray = true }
        };

        var snapshot = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("3", "settings.get")).Result);

        Assert.Equal("dark", snapshot.General.ThemeMode);
        Assert.True(snapshot.General.LaunchToTray);
    }

    [Fact]
    public void UnknownMethodIsRejected()
    {
        var host = new Host();

        var response = host.Handler.Handle(Request("4", "appearance.setBlurStrength", new { value = 80 }));

        Assert.Equal("unsupportedMethod", response.Error!.Code);
    }

    [Fact]
    public void RequestEnvelopeIsParsedFromWireJson()
    {
        var host = new Host();
        var revision = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("1", "settings.get")).Result).Revision;
        var json =
            $"{{\"type\":\"request\",\"id\":\"7\",\"method\":\"appearance.setIconSkinStyle\"," +
            $"\"params\":{{\"style\":\"gradient\",\"expectedRevision\":{revision}}}}}";

        var request = JsonSerializer.Deserialize<SettingsRequestEnvelope>(json, SettingsProtocolJson.Options)!;
        var result = Assert.IsType<SetIconSkinStyleResult>(host.Handler.Handle(request).Result);

        Assert.Equal("7", request.Id);
        Assert.Equal("gradient", result.IconSkinStyle);
    }

    [Fact]
    public void ResponsesSerializeWithCamelCaseKeysAndWireStringValues()
    {
        var host = new Host();
        host.Handler.Handle(Request("1", "settings.get"));
        var response = host.Handler.Handle(Request("3", "appearance.setIconSkinStyle", new { style = "gradient" }));

        var json = JsonSerializer.Serialize(response, SettingsProtocolJson.Options);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("response", root.GetProperty("type").GetString());
        Assert.Equal("3", root.GetProperty("id").GetString());
        Assert.False(root.TryGetProperty("Result", out _));
        var result = root.GetProperty("result");
        Assert.Equal("gradient", result.GetProperty("iconSkinStyle").GetString());
        Assert.True(result.TryGetProperty("revision", out _));
    }

    [Fact]
    public void SnapshotsSerializeWithNestedGeneralAndAppearanceObjects()
    {
        var host = new Host();
        var snapshot = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("1", "settings.get")).Result);

        var json = JsonSerializer.Serialize(snapshot, SettingsProtocolJson.Options);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.True(root.TryGetProperty("revision", out _));
        Assert.Equal("system", root.GetProperty("general").GetProperty("themeMode").GetString());
        Assert.False(root.GetProperty("general").GetProperty("launchToTray").GetBoolean());
        Assert.Equal("flat", root.GetProperty("appearance").GetProperty("iconSkinStyle").GetString());
        Assert.True(root.GetProperty("appearance").GetProperty("showShortcutArrow").GetBoolean());
    }

    [Fact]
    public void SettingsChangedEventSerializesWithEventNameAndSnapshotData()
    {
        var host = new Host();
        var snapshot = Assert.IsType<SettingsSnapshot>(
            host.Handler.Handle(Request("1", "settings.get")).Result);

        var json = JsonSerializer.Serialize(new SettingsEventEnvelope { Data = snapshot }, SettingsProtocolJson.Options);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("event", root.GetProperty("type").GetString());
        Assert.Equal("settings.changed", root.GetProperty("event").GetString());
        Assert.True(root.GetProperty("data").TryGetProperty("revision", out _));
    }

    [Fact]
    public void CollapsedStyleKeepsLegacyPreferencesAndResetsWithTitleLayout()
    {
        var settings = new AppSettings
        {
            Appearance = JsonSerializer.Deserialize<GlobalAppearanceSettings>("""{"CompactCollapsedBoxes":false}""")!
        };
        var old = SettingsSnapshot.Capture(settings).Appearance.TitleBar;
        Assert.False(old.CompactCollapsed);
        Assert.True(old.ShowCollapsedDetails);

        settings.Appearance.CompactCollapsedBoxes = true;
        settings.Appearance.ShowCollapsedDetails = false;
        settings.Appearance = JsonSerializer.Deserialize<GlobalAppearanceSettings>(JsonSerializer.Serialize(settings.Appearance))!;
        AppearanceDefaults.Restore(settings, [], AppearanceGroup.TitleText);
        var title = SettingsSnapshot.Capture(settings).Appearance.TitleBar;
        Assert.True(title.CompactCollapsed);
        Assert.False(title.ShowCollapsedDetails);
        AppearanceDefaults.Restore(settings, [], AppearanceGroup.TitleLayout);
        Assert.True(SettingsSnapshot.Capture(settings).Appearance.TitleBar.ShowCollapsedDetails);
    }

    [Fact]
    public void SnapshotUsesTheFirstBoxAndResolvesLegacyOpacityAndArgb()
    {
        var host = new Host { FirstBox = new DesktopBox { ViewMode = BoxViewMode.List } };
        host.Settings.Appearance.UseAcrylicBoxes = true;
        host.FirstBox.Appearance.Opacity = 0.5;
        host.FirstBox.Appearance.Background = "#FF123456";
        var first = host.Handler.Snapshot();
        Assert.Equal(36, first.Appearance.BoxSurface.BackgroundOpacity, 5);
        Assert.Equal("#123456", first.Appearance.BoxSurface.Background);
        Assert.Equal("auto", first.Appearance.TitleBar.Color);
        Assert.Equal("list", first.Appearance.Icons.ViewMode);
        host.FirstBox.Appearance.BackgroundOpacity = 0.25;
        Assert.Equal(25, host.Handler.Snapshot().Appearance.BoxSurface.BackgroundOpacity);
        host.FirstBox = null;
        Assert.Equal(3, host.Handler.Snapshot().Revision);
    }

    [Theory]
    [InlineData("settings.setHotkeys", """{"showDesktop":{"enabled":true,"key":"F12","modifiers":["alt","shift"]}}""")]
    [InlineData("settings.setBackup", """{"dailyBackup":false,"intervalHours":8760,"retentionDays":365}""")]
    [InlineData("settings.setUpdates", """{"checkOnStartup":false}""")]
    [InlineData("settings.setGeneral", """{"themeMode":"dark","startWithWindows":true}""")]
    [InlineData("settings.setWidgetAppearance", """{"centerEnabled":true,"centerThemeMode":"dark","cornerRadius":12}""")]
    [InlineData("settings.setWidgetAppearance", """{"acrylic":{"followBoxAppearance":false,"background":"#123456","backgroundOpacity":60,"blurStrength":80}}""")]
    [InlineData("settings.setBoxSurface", """{"borderColor":"auto","backgroundOpacity":0}""")]
    [InlineData("settings.setTitleBar", """{"fontFamily":"Arial","fontSize":10.5}""")]
    [InlineData("settings.setTitleBar", """{"compactCollapsed":true,"showCollapsedDetails":false}""")]
    [InlineData("settings.setIcons", """{"viewMode":"list","sortMode":"modified","labelFontSize":8.5}""")]
    [InlineData("settings.setDesktopIconLabel", """{"customEnabled":false}""")]
    [InlineData("settings.setIconSkin", """{"style":"gradient","enabled":true,"showShortcutArrow":false}""")]
    public async Task AcceptsSectionPatchesAndReturnsTheLiveSnapshot(string method, string json)
    {
        var host = new Host();
        var request = Request("p", method, new { patch = JsonSerializer.Deserialize<JsonElement>(json), expectedRevision = 1 });
        var response = await host.Handler.HandleAsync(request);
        Assert.Null(response.Error);
        Assert.Single(host.Patches);
        Assert.Equal(host.Handler.Snapshot(), Assert.IsType<SettingsSnapshot>(response.Result));
    }

    [Theory]
    [InlineData("settings.setHotkeys", """{"showDesktop":{"enabled":true,"key":"65","modifiers":["control"]}}""")]
    [InlineData("settings.setHotkeys", """{"showDesktop":{"enabled":true,"key":"A","modifiers":[]}}""")]
    [InlineData("settings.setHotkeys", """{"showDesktop":{"enabled":true,"key":"A","modifiers":["alt","alt"]}}""")]
    [InlineData("settings.setHotkeys", """{"showDesktop":{"enabled":true,"key":"A","modifiers":["meta"]}}""")]
    [InlineData("settings.setHotkeys", """{"widgetCenterAvailable":true}""")]
    [InlineData("settings.setBackup", """{"intervalHours":0}""")]
    [InlineData("settings.setBackup", """{"retentionDays":366}""")]
    [InlineData("settings.setBackup", """{"directory":"relative"}""")]
    [InlineData("settings.setUpdates", """{"checkOnStartup":1}""")]
    [InlineData("settings.setIconSkin", """{"enabled":true,"style":"neon"}""")]
    [InlineData("settings.setWidgetAppearance", """{"centerEnabled":true,"acrylic":{"background":"#123456"}}""")]
    [InlineData("settings.setWidgetAppearance", """{"centerThemeMode":"night"}""")]
    [InlineData("settings.setWidgetAppearance", """{"cornerRadius":21}""")]
    [InlineData("settings.setIconSkin", """{"appPlate":"#FFFFZZ"}""")]
    [InlineData("settings.setIconSkin", """{"appSizePercent":71}""")]
    [InlineData("settings.setIconSkin", """{"appSizePercent":101}""")]
    [InlineData("settings.setIconSkin", """{"appCornerPercent":-1}""")]
    [InlineData("settings.setIconSkin", """{"appCornerPercent":33}""")]
    [InlineData("settings.setIcons", """{"viewMode":"0"}""")]
    [InlineData("settings.setGeneral", """{"launchToTray":true,"unknown":false}""")]
    [InlineData("settings.setGeneral", """{"themeMode":null}""")]
    [InlineData("settings.setGeneral", """{"launchToTray":false,"launchToTray":true}""")]
    [InlineData("settings.setTitleBar", """{"height":57}""")]
    [InlineData("settings.setBoxSurface", """{"borderWidth":"3"}""")]
    [InlineData("settings.setDesktopIconLabel", """{"customEnabled":false,"fontSize":9}""")]
    [InlineData("settings.setIconSkin", "{}")]
    [InlineData("settings.resetAppearance", """{"accidental":true}""")]
    [InlineData("settings.resetAppearanceGroup", """{"group":"unknown"}""")]
    [InlineData("settings.resetAppearanceGroup", """{"group":"1"}""")]
    [InlineData("settings.resetAppearanceGroup", """{"group":"highlight","all":true}""")]
    public async Task InvalidPatchDoesNotApplyAnyField(string method, string json)
    {
        var host = new Host();
        var request = Request("p", method, new { patch = JsonSerializer.Deserialize<JsonElement>(json) });
        var response = await host.Handler.HandleAsync(request);
        Assert.Equal("invalidParams", response.Error?.Code);
        Assert.Empty(host.Patches);
    }

    [Fact]
    public async Task GroupResetIsRevisionCheckedAndNeverFallsBackToFullReset()
    {
        var host = new Host();
        foreach (var group in Enum.GetValues<AppearanceGroup>())
        {
            var patch = new { group = JsonNamingPolicy.CamelCase.ConvertName(group.ToString()) };
            var stale = Request("old", "settings.resetAppearanceGroup", new { patch, expectedRevision = 0 });
            Assert.Equal("revisionConflict", (await host.Handler.HandleAsync(stale)).Error?.Code);
            var response = await host.Handler.HandleAsync(Request("g", "settings.resetAppearanceGroup", new { patch }));
            Assert.Null(response.Error);
            Assert.Equal(new SettingsPatch.ResetAppearanceGroup(group), host.Patches.Last());
        }
        Assert.Equal(Enum.GetValues<AppearanceGroup>().Length, host.Patches.Count);
    }

    [Fact]
    public async Task PatchAndResetObserveExternalChangesAndRejectStaleRevisions()
    {
        var host = new Host();
        var patch = new { enabled = true, style = "gradient", showShortcutArrow = false, appSizePercent = 88, appCornerPercent = 0 };
        var request = Request("p", "settings.setIconSkin", new { patch, expectedRevision = 1 });
        var response = await host.Handler.HandleAsync(request);
        var snapshot = Assert.IsType<SettingsSnapshot>(response.Result);
        Assert.Equal(2, snapshot.Revision);
        Assert.True(snapshot.Appearance.IconSkin.Enabled);
        Assert.False(snapshot.Appearance.IconSkin.ShowShortcutArrow);
        Assert.Equal("gradient", snapshot.Appearance.IconSkin.Style);
        Assert.Equal(88, snapshot.Appearance.IconSkin.AppSizePercent);
        Assert.Equal(0, snapshot.Appearance.IconSkin.AppCornerPercent);
        Assert.Equal("revisionConflict", (await host.Handler.HandleAsync(request)).Error?.Code);
        host.Settings.ShowHiddenFiles = true;
        var reset = Request("r", "settings.resetAppearance", new { expectedRevision = 2 });
        Assert.Equal(3, (await host.Handler.HandleAsync(reset)).Error?.Revision);
        Assert.Single(host.Patches);
        var success = await host.Handler.HandleAsync(Request("r", "settings.resetAppearance", new { expectedRevision = 3 }));
        var resetSkin = Assert.IsType<SettingsSnapshot>(success.Result).Appearance.IconSkin;
        Assert.False(resetSkin.Enabled);
        Assert.Equal(96, resetSkin.AppSizePercent);
        Assert.Equal(27, resetSkin.AppCornerPercent);
    }

    [Fact]
    public async Task DesktopCommandsReturnTheRuntimeStatus()
    {
        var host = new Host();
        var invalid = await host.Handler.HandleAsync(Request("a", "desktop.setPaused", new { paused = 1 }));
        Assert.Equal("invalidParams", invalid.Error?.Code);
        var paused = await host.Handler.HandleAsync(Request("b", "desktop.setPaused", new { paused = true }));
        Assert.True(Assert.IsType<DesktopStatusSnapshot>(paused.Result).Paused);
        var reconnected = await host.Handler.HandleAsync(Request("c", "desktop.reconnect"));
        Assert.True(Assert.IsType<DesktopStatusSnapshot>(reconnected.Result).Connected);
        Assert.Equal(host.DesktopStatus, (await host.Handler.HandleAsync(Request("d", "desktop.getStatus"))).Result);
    }

    private static SettingsRequestEnvelope Request(string id, string method) =>
        new() { Id = id, Method = method };

    private static SettingsRequestEnvelope Request<T>(string id, string method, T parameters) => new()
    {
        Id = id,
        Method = method,
        Params = JsonSerializer.SerializeToElement(parameters, SettingsProtocolJson.Options)
    };

    /// <summary>Stands in for the host: one live settings object and the applied-style log.</summary>
    private sealed class Host : ISettingsRuntime
    {
        public Host(string sessionId = "session-test")
        {
            Handler = new SettingsCommandHandler(
                () => Settings,
                style =>
                {
                    AppliedStyles.Add(style);
                    Settings.Appearance.IconSkinStyle = style;
                },
                sessionId, this);
        }

        public DesktopBox? FirstBox { get; set; }
        public SettingsCapabilities Capabilities => new(true, ["Arial"]);
        public DesktopStatusSnapshot DesktopStatus { get; private set; } =
            new(true, false, new("registered", "disabled", "disabled"));
        public List<SettingsPatch> Patches { get; } = [];

        public void SetPaused(bool paused) => DesktopStatus = DesktopStatus with { Connected = !paused, Paused = paused };

        public Task ReconnectDesktopAsync()
        {
            SetPaused(false);
            return Task.CompletedTask;
        }

        public Task ApplyAsync(SettingsPatch patch)
        {
            Patches.Add(patch);
            if (patch is SettingsPatch.IconSkin skin)
            {
                if (skin.Enabled is { } enabled) Settings.Appearance.IconSkinEnabled = enabled;
                if (skin.AppSizePercent is { } size) Settings.Appearance.AppIconSizePercent = size;
                if (skin.AppCornerPercent is { } corner) Settings.Appearance.AppIconCornerPercent = corner;
                if (skin.ShowShortcutArrow is { } arrow) Settings.Appearance.ShowShortcutArrow = arrow;
                if (SettingsProtocolJson.TryParseIconSkinStyle(skin.Style, out var style))
                    Settings.Appearance.IconSkinStyle = style;
            }
            if (patch is SettingsPatch.ResetAppearance) Settings.Appearance = new GlobalAppearanceSettings();
            return Task.CompletedTask;
        }

        public AppSettings Settings { get; set; } = new();
        public List<IconSkinStyle> AppliedStyles { get; } = [];
        public SettingsCommandHandler Handler { get; }
    }
}
