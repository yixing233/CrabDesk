using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Native;
using CrabDesk.Runtime;

namespace CrabDesk.Host;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var command = HostCommand.Parse(args);
        using var commands = new InstanceCommands(command);
        if (!commands.Primary || command == HostCommand.Exit) return 0;

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        using var pump = new Control();
        _ = pump.Handle;
        using var context = new ApplicationContext();
        using var host = new DesktopHost(pump, context);
        Application.ThreadException += (_, e) => host.Fail(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception failure) DiagnosticLog.Error("Fatal host exception", failure);
            host.Dispose();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => host.Dispose();
        Application.ApplicationExit += (_, _) => host.Dispose();
        host.Dispatch(() => host.Start(commands, command, args.Contains("--background", StringComparer.OrdinalIgnoreCase)));
        Application.Run(context);
        return host.ExitCode;
    }
}

internal sealed class DesktopHost(Control pump, ApplicationContext context) : IDisposable
{
    private CrabDeskRuntime? _runtime;
    private SettingsRuntimeBridge? _bridge;
    private int _closed;
    internal int ExitCode { get; private set; }

    internal bool Dispatch(Action action)
    {
        if (Volatile.Read(ref _closed) != 0) return false;
        try
        {
            pump.BeginInvoke(() => { if (_closed == 0) action(); });
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }

    internal async void Start(InstanceCommands commands, HostCommand first, bool background)
    {
        try
        {
            var runtime = _runtime = new CrabDeskRuntime(action => Dispatch(action), AcrylicBlurFactory.CreateFactory);
            runtime.ExitRequested += (_, _) => Shutdown();
            await runtime.InitializeAsync();
            if (_closed != 0) return;

            _bridge = ConnectSettings(runtime, SettingsUnavailable);
            runtime.ShowSettingsRequested += (_, request) => OpenSettings(request.Page);
            runtime.AiOrganizationRequested += (_, _) => OpenSettings("ai");
            commands.Listen(Dispatch, Execute);
            Dispatch(runtime.PrewarmDesktopConfirmation);
            if (first != HostCommand.Activate ||
                first.ShowOnStartup(background, runtime.State.Settings.DesktopBehavior.LaunchToTray))
                Execute(first);
        }
        catch (Exception error) { Fail(error); }
    }

    internal SettingsRuntimeBridge ConnectSettings(CrabDeskRuntime runtime, Action<string, Guid?> unavailable)
    {
        var fonts = new Lazy<FontCatalog>(() => new FontCatalog());
        var settings = new SettingsRuntime(runtime,
            () => new SettingsCapabilities(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000), fonts.Value.FontFamilies),
            _ => { }); // Tauri observes the theme through the settings snapshot.
        return new SettingsRuntimeBridge(runtime, settings, Dispatch, unavailable);
    }

    private void OpenSettings(string? page)
    {
        if (_closed != 0) return;
        Guid? widgetId = null;
        if (page == "widgets") _runtime!.TryConsumeWidgetNavigation(out widgetId);
        _bridge!.Launcher.Open(page == "smart-organization" ? "organization" : page, widgetId: widgetId);
    }

    private void SettingsUnavailable(string page, Guid? widgetId)
    {
        if (_closed != 0) return;
        var result = MessageBox.Show("无法打开设置。请检查设置程序和 Microsoft Edge WebView2 Runtime 是否安装完整。",
            "CrabDesk", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
        if (result == DialogResult.Retry)
            Dispatch(() => _bridge!.Launcher.Open(page, widgetId: widgetId));
    }

    private void Execute(HostCommand command)
    {
        var runtime = _runtime!;
        switch (command.Name)
        {
            case "Exit": Shutdown(); break;
            case "Organize": runtime.SmartOrganize(); break;
            case "AiOrganize": OpenSettings("ai"); break;
            case "CreateBox":
                if (DesktopContextMenuPositionStore.TryConsume(out var position))
                    runtime.AddBoxAtScreenPoint(position.X, position.Y);
                else runtime.AddBox();
                break;
            case "Reconnect": _ = runtime.ReconnectDesktopAsync(); break;
            case "RefreshDesktop": runtime.RequestDesktopRefresh(); break;
            case "UndoOrganization": runtime.UndoLastOrganization(); break;
            case "Widgets": runtime.OpenWidgetEditor(); break;
            default: OpenSettings(command.Page); break;
        }
    }

    internal void Fail(Exception failure)
    {
        DiagnosticLog.Error("Desktop host failed", failure);
        ExitCode = 1;
        Shutdown();
    }

    private void Shutdown()
    {
        Dispose();
        context.ExitThread();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        try { _bridge?.Dispose(); }
        catch (Exception error) { DiagnosticLog.Error("Settings shutdown failed", error); }
        try { _runtime?.Dispose(); }
        catch (Exception error) { DiagnosticLog.Error("Desktop shutdown failed", error); ExitCode = 1; }
    }
}
