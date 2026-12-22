using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.WinUI.Tests;

public sealed class SettingsWindowLauncherTests
{
    [Theory]
    [InlineData(null, false, "general")]
    [InlineData("appearance", false, "appearance")]
    [InlineData("appearance", true, "appearance")]
    [InlineData("widgets", false, "widgets")]
    [InlineData("boxes", false, "boxes")]
    [InlineData("organization", true, "organization")]
    [InlineData("ai", false, "ai")]
    public void MissingExecutableAndLegacyRoutesOpenTheRequestedPage(string? page, bool legacy, string expected)
    {
        var pages = new List<string>();
        using var launcher = new SettingsWindowLauncher(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".exe"),
            "unused", _ => false, action => action(), (route, _) => pages.Add(route));
        launcher.Open(page, legacy);
        Assert.Equal(expected, Assert.Single(pages));
    }

    [Fact]
    public void WidgetFallbackPreservesTheRequestedEditor()
    {
        var widgetId = Guid.NewGuid();
        var opened = new List<(string Page, Guid? Id)>();
        using var launcher = new SettingsWindowLauncher("", "unused", _ => false, action => action(),
            (page, id) => opened.Add((page, id)));
        launcher.Open("widgets", widgetId: widgetId);
        var target = Assert.Single(opened);
        Assert.Equal("widgets", target.Page);
        Assert.Equal(widgetId, target.Id);
    }

    [Fact]
    public void LegacyNavigationOnlyAcceptsOrganizationFallbacks()
    {
        var pages = new List<string>();
        using var launcher = new SettingsWindowLauncher("", "unused", _ => false, action => action(), (route, _) => pages.Add(route));
        SettingsResponseEnvelope? Navigate(string page) => launcher.Handle(new SettingsRequestEnvelope
        {
            Method = "window.openLegacy",
            Params = JsonSerializer.SerializeToElement(new { page })
        });
        Assert.Null(Navigate("organization")!.Error);
        Assert.Equal("invalidParams", Navigate("unknown")!.Error?.Code);
        Assert.Equal("invalidParams", Navigate("general")!.Error?.Code);
        Assert.Equal("invalidParams", Navigate("widgets")!.Error?.Code);
        Assert.Equal("invalidParams", Navigate("boxes")!.Error?.Code);
        Assert.Equal("organization", Assert.Single(pages));
    }

    // Uses the actual packaged WebView and a private in-memory settings host.
    // The test process never initializes desktop takeover or touches user settings.
    [SettingsWindowFact]
    public void WindowRoutesRestoresReopensAndExitsWithTheHost()
    {
        using var host = new WindowHost();
        host.Launcher.Open("general");
        host.Launcher.Open("appearance");
        using var first = host.WaitForPage("appearance");
        host.WaitUntil(() => VisibleHandle(first) != IntPtr.Zero);
        var handle = VisibleHandle(first);
        ShowWindowAsync(handle, 6); // SW_MINIMIZE
        host.WaitUntil(() => IsIconic(handle));
        host.Launcher.Open("general");
        using var restored = host.WaitForPage("general");
        Assert.Equal(first.Id, restored.Id);
        Assert.False(IsIconic(handle));

        host.Launcher.Open("general");
        using var repeated = host.WaitForPage("general");
        Assert.Equal(first.Id, repeated.Id);
        host.Launcher.Open("widgets", widgetId: host.WidgetId);
        using var widgets = host.WaitForPage("widgets");
        Assert.Equal(first.Id, widgets.Id);
        Assert.Contains("widgets.list", host.Requests);
        Assert.Contains("widgets.monitors", host.Requests);
        host.Launcher.Open("boxes");
        using var boxes = host.WaitForPage("boxes");
        Assert.Equal(first.Id, boxes.Id);
        Assert.Contains("boxes.list", host.Requests);
        foreach (var page in new[] { "hotkeys", "backup", "about", "organization", "ai" })
        {
            host.Launcher.Open(page);
            using var window = host.WaitForPage(page);
            Assert.Equal(first.Id, window.Id);
            if (page == "backup") host.WaitUntil(() => host.Requests.Contains("backup.list"));
            if (page == "about") host.WaitUntil(() => host.Requests.Contains("about.get"));
            if (page == "organization") host.WaitUntil(() => host.Requests.Contains("organization.get"));
            if (page == "ai") host.WaitUntil(() => host.Requests.Contains("ai.state"));
        }
        host.Launcher.Open("organization", legacy: true);
        Assert.Equal("organization", Assert.Single(host.LegacyPages));
        host.LegacyPages.Clear();
        Assert.True(first.CloseMainWindow());
        host.WaitUntil(() => first.HasExited && !host.Server.HasEventClient && !host.Server.HasClient);
        Assert.Empty(host.LegacyPages);

        host.Launcher.Open("appearance");
        using var reopened = host.WaitForPage("appearance");
        Assert.NotEqual(first.Id, reopened.Id);
        host.Launcher.Dispose();
        host.WaitUntil(() => reopened.HasExited);
        Assert.Empty(host.LegacyPages);
    }

    [SettingsWindowFact]
    public void MissingPresentationFallsBackAndReleasesTheWindow()
    {
        using var host = new WindowHost();
        host.Launcher.Open("general");
        using var process = host.WaitForPage("general");
        host.DropNavigation = true;
        host.Launcher.Open("appearance");
        host.WaitUntil(() => host.LegacyPages.Count > 0);
        Assert.Equal("appearance", Assert.Single(host.LegacyPages));
        host.WaitUntil(() => process.HasExited && !host.Server.HasEventClient && !host.Server.HasClient);
        Assert.Empty(host.Presentations);
    }

    [SettingsWindowFact]
    public void LosingTheHostConnectionExitsTheWindow()
    {
        using var host = new WindowHost();
        host.Launcher.Open("general");
        using var process = host.WaitForPage("general");
        host.Server.Dispose();
        host.WaitUntil(() => process.HasExited);
        Assert.Empty(host.LegacyPages);
    }

    [SettingsWindowFact]
    public void RejectedHandshakeFallsBackToTheLastRequestedPage()
    {
        using var host = new WindowHost { RejectHello = true };
        host.Launcher.Open("general");
        host.Launcher.Open("appearance");
        host.WaitUntil(() => host.LegacyPages.Count > 0);
        Assert.True(host.ReceivedHello);
        Assert.Equal("appearance", Assert.Single(host.LegacyPages));
        Assert.Empty(host.Presentations);
    }

    private static IntPtr VisibleHandle(Process process)
    {
        process.Refresh();
        return process.MainWindowHandle;
    }

    private sealed class SettingsWindowFactAttribute : FactAttribute
    {
        public SettingsWindowFactAttribute()
        {
            if (!Environment.UserInteractive || !File.Exists(SettingsWindowLauncher.Executable))
                Skip = "Requires the built Tauri window and an interactive Windows session.";
        }
    }

    private sealed class WindowHost : IDisposable
    {
        private readonly BlockingCollection<Action> _dispatcher = new();
        private readonly SettingsCommandHandler _commands = new(() => new AppSettings(), _ => { }, "test");
        public SettingsPipeServer Server { get; }
        public SettingsWindowLauncher Launcher { get; }
        public List<string> LegacyPages { get; } = [];
        public Queue<(int Pid, string Page)> Presentations { get; } = new();
        public bool RejectHello { get; init; }
        public bool DropNavigation { get; set; }
        public bool ReceivedHello { get; private set; }
        public Guid WidgetId { get; } = Guid.NewGuid();
        public List<string> Requests { get; } = [];

        public WindowHost()
        {
            var pipe = $"CrabDesk.WindowTest.{Guid.NewGuid():N}";
            Server = new SettingsPipeServer(pipe, DispatchAsync);
            Launcher = new SettingsWindowLauncher(SettingsWindowLauncher.Executable,
                pipe, message => DropNavigation && message.Event == "navigate" || Server.Publish(message),
                _dispatcher.Add, (page, _) => LegacyPages.Add(page));
            Server.EventClientConnected += () => _dispatcher.Add(Launcher.SendNavigation);
            Server.Start();
        }

        private Task<SettingsResponseEnvelope> DispatchAsync(SettingsRequestEnvelope request)
        {
            var completion = new TaskCompletionSource<SettingsResponseEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
            _dispatcher.Add(() => completion.SetResult(Handle(request)));
            return completion.Task;
        }

        private SettingsResponseEnvelope Handle(SettingsRequestEnvelope request)
        {
            Requests.Add(request.Method);
            if (request.Method == "organization.get")
                return new() { Id = request.Id, Result = new { settings = new OrganizationSettings(),
                    rules = Array.Empty<object>(), conflicts = Array.Empty<object>(), boxes = Array.Empty<object>(), canUndo = false } };
            if (request.Method == "ai.state")
                return new() { Id = request.Id, Result = new { workspaceRevision = 1, items = Array.Empty<object>(),
                    labels = Array.Empty<object>(), messages = Array.Empty<object>(), running = false, hasPreview = false, status = "" } };
            if (request.Method == "backup.list")
                return new() { Id = request.Id, Result = new { id = Guid.NewGuid(), entries = Array.Empty<object>(), hasMore = false } };
            if (request.Method == "about.get")
                return new() { Id = request.Id, Result = new { version = "test", configDirectory = "", backupDirectory = "",
                    update = new { status = "notChecked", canDownload = false } } };
            if (request.Method == "widgets.list")
                return new() { Id = request.Id, Result = new[] { new { id = WidgetId, kind = "todo", title = "Test",
                    placement = "desktop", size = "medium", monitorId = "test", tasks = Array.Empty<object>(),
                    typography = new { fontScale = 100, italic = false } } } };
            if (request.Method is "widgets.monitors" or "boxes.list")
                return new() { Id = request.Id, Result = Array.Empty<object>() };
            if (request.Method == "hello")
            {
                ReceivedHello = true;
                if (RejectHello)
                    return new() { Id = request.Id, Error = new("protocolVersionUnsupported", "Test rejection") };
            }
            if (request.Method == "desktop.getStatus")
                return new() { Id = request.Id, Result = new DesktopStatusSnapshot(false, true,
                    new("disabled", "disabled", "disabled")) };

            var response = Launcher.Handle(request) ?? _commands.Handle(request);
            if (request.Method == "window.presented" && response.Error is null)
                Presentations.Enqueue((request.Params.GetProperty("pid").GetInt32(),
                    request.Params.GetProperty("page").GetString()!));
            return response;
        }

        public Process WaitForPage(string expected)
        {
            WaitUntil(() => Presentations.Count > 0 || LegacyPages.Count > 0);
            Assert.Empty(LegacyPages);
            var (pid, page) = Presentations.Dequeue();
            Assert.Equal(expected, page);
            return Process.GetProcessById(pid);
        }

        public void WaitUntil(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            while (!condition())
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(14))
                    throw new TimeoutException($"Window timed out. hello={ReceivedHello}, events={Server.HasEventClient}");
                if (_dispatcher.TryTake(out var work, 20)) work();
            }
        }

        public void Dispose()
        {
            Launcher.Dispose();
            Server.Dispose();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
}
