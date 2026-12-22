using System.Threading;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Native;
using CrabDesk.Runtime;
using CrabDesk.WinUI.Services;
using CrabDesk.WinUI.Windows;
using CrabDesk.WinUI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace CrabDesk.WinUI;

public partial class App : Application
{
    private readonly ServiceProvider _services;
    private readonly List<RegisteredWaitHandle> _commandListeners = [];
    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;
    private EventWaitHandle? _activateEvent;
    private EventWaitHandle? _exitEvent;
    private EventWaitHandle? _organizeEvent;
    private EventWaitHandle? _aiOrganizeEvent;
    private EventWaitHandle? _createBoxEvent;
    private EventWaitHandle? _reconnectEvent;
    private EventWaitHandle? _refreshDesktopEvent;
    private readonly Dictionary<(string Page, bool Legacy), EventWaitHandle> _settingsEvents = [];
    private EventWaitHandle? _undoOrganizationEvent;
    private MainWindow? _window;
    private AiOrganizationWindow? _aiOrganizationWindow;
    private CrabDeskRuntime? _runtime;
    private SettingsRuntimeBridge? _settingsBridge;
    private int _runtimeDisposed;

    public App()
    {
        InitializeComponent();
        var services = new ServiceCollection();
        ConfigureServices(services);
        _services = services.BuildServiceProvider();
        AppDiagnostic.Info($"WinUI startup pid={Environment.ProcessId}");
        UnhandledException += (_, args) =>
        {
            // Full ToString: XamlParseException keeps the failing element and
            // inner exception only in ToString(), Message alone is too vague.
            AppDiagnostic.Error($"WinUI UnhandledException hresult=0x{args.Exception.HResult:X8} message={args.Message}", args.Exception);
            try
            {
                if (App.Current.Resources.Count > 0)
                {
                    AppDiagnostic.Info($"Resource dump on crash keys={string.Join(",", App.Current.Resources.Keys.Cast<object>().Take(40))}");
                }
            }
            catch
            {
                // Diagnostics only.
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                AppDiagnostic.Error($"WinUI AppDomain exception terminating={args.IsTerminating}", exception);
            }
            TryDisposeRuntime("AppDomain.UnhandledException");
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDisposeRuntime("ProcessExit");
    }

    public static App CurrentApp => (App)Current;

    public static T GetService<T>() where T : notnull =>
        CurrentApp._services.GetRequiredService<T>();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var commandLine = Environment.GetCommandLineArgs();
        var exit = commandLine.Any(argument =>
            string.Equals(argument, "--exit", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(argument, "--exit-existing", StringComparison.OrdinalIgnoreCase));
        var organize = commandLine.Any(argument => string.Equals(argument, "--organize", StringComparison.OrdinalIgnoreCase));
        var aiOrganize = commandLine.Any(argument => string.Equals(argument, "--ai-organize", StringComparison.OrdinalIgnoreCase));
        var createBox = commandLine.Any(argument => string.Equals(argument, "--create-box", StringComparison.OrdinalIgnoreCase));
        var reconnect = commandLine.Any(argument => string.Equals(argument, "--reconnect", StringComparison.OrdinalIgnoreCase));
        var refreshDesktop = commandLine.Any(argument => string.Equals(argument, "--refresh-desktop", StringComparison.OrdinalIgnoreCase));
        var undoOrganization = commandLine.Any(argument => string.Equals(argument, "--undo-organization", StringComparison.OrdinalIgnoreCase));
        var legacySettings = commandLine.Contains("--legacy-settings", StringComparer.OrdinalIgnoreCase);
        var showSettings = legacySettings || commandLine.Contains("--show-settings", StringComparer.OrdinalIgnoreCase);
        var settingsPage = GetArgumentValue(commandLine, "--show-settings")?.ToLowerInvariant();
        var showWidgets = settingsPage == "widgets" || commandLine.Contains("--show-widgets", StringComparer.OrdinalIgnoreCase);
        if (showWidgets) settingsPage = "widgets";
        if (settingsPage == "diagnostics") settingsPage = "about";
        if (settingsPage is null || !SettingsCommandHandler.Routes.Contains(settingsPage)) settingsPage = "general";
        var validationPage = GetArgumentValue(commandLine, "--validation-page");
        var validationTheme = GetArgumentValue(commandLine, "--validation-theme");
        var validationScale = GetArgumentValue(commandLine, "--validation-scale");
        var validationWidth = GetArgumentValue(commandLine, "--validation-width");
        var validationHeight = GetArgumentValue(commandLine, "--validation-height");
        var validationPane = GetArgumentValue(commandLine, "--validation-pane");
        _singleInstanceMutex = new Mutex(true, @"Local\CrabDesk.SingleInstance", out var createdNew);
        _ownsSingleInstanceMutex = createdNew;
        if (!createdNew)
        {
            SignalExistingInstance(GetCommandEventName(
                exit,
                organize,
                aiOrganize,
                createBox,
                reconnect,
                refreshDesktop,
                showSettings || showWidgets,
                legacySettings,
                settingsPage,
                undoOrganization));
            Exit();
            return;
        }
        if (exit)
        {
            DisposeInstanceResources();
            Exit();
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.Activate");
        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.Exit");
        _organizeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.Organize");
        _aiOrganizeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.AiOrganize");
        _createBoxEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.CreateBox");
        _reconnectEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.Reconnect");
        _refreshDesktopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.RefreshDesktop");
        foreach (var page in SettingsCommandHandler.Routes)
        {
            foreach (var legacy in new[] { false, true })
                _settingsEvents[(page, legacy)] = new EventWaitHandle(false, EventResetMode.AutoReset, SettingsEvent(page, legacy));
        }
        _undoOrganizationEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CrabDesk.UndoOrganization");

        var runtime = GetService<CrabDeskRuntime>();
        _runtime = runtime;
        await runtime.InitializeAsync();
        AppDiagnostic.Info("Runtime initialized; creating MainWindow");
        GetService<IThemeService>().Apply(runtime.State.Settings.ThemeMode);

        _window = GetService<MainWindow>();
        AppDiagnostic.Info("MainWindow created");

        StartSettingsPipeServer(runtime, _window.DispatcherQueue);
        if (Enum.TryParse<ApplicationThemeMode>(validationTheme, true, out var requestedTheme))
        {
            GetService<IThemeService>().Apply(requestedTheme);
        }
        if (double.TryParse(validationScale, out var scale) &&
            double.TryParse(validationWidth, out var width) &&
            double.TryParse(validationHeight, out var height))
        {
            _window.ApplyValidationViewport(width, height, scale);
        }
        _window.ApplyValidationPane(validationPane);
        runtime.ShowSettingsRequested += (_, eventArgs) => OpenSettings(eventArgs.Page);
        runtime.AiOrganizationRequested += (_, _) => OpenSettings("ai");
        runtime.ExitRequested += (_, _) => Shutdown();
        StartCommandListeners(runtime, _window.DispatcherQueue);
        // A context-menu invocation may start CrabDesk as the first instance,
        // in which case there is no resident process to signal above.
        if (refreshDesktop) runtime.RequestDesktopRefresh();
        // Building the confirmation window on first use would stall the
        // shared UI thread right after the user clicks "删除盒子"; build it
        // once now, while idle, so a confirmation only has to show it.
        _window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, runtime.PrewarmDesktopConfirmation);

        if (organize) runtime.SmartOrganize();
        if (aiOrganize) OpenSettings("ai", legacySettings);
        if (createBox) CreateBoxFromContext(runtime);
        if (undoOrganization) runtime.UndoLastOrganization();

        var background = refreshDesktop || commandLine.Any(argument =>
            string.Equals(argument, "--background", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(validationPage))
        {
            ShowLegacySettings(validationPage);
        }
        else if (!aiOrganize && (showSettings || showWidgets || (!background && !runtime.State.Settings.DesktopBehavior.LaunchToTray)))
        {
            OpenSettings(settingsPage, legacySettings);
        }
    }

    private void OpenSettings(string? page = null, bool legacy = false)
    {
        if (page == "smart-organization") page = "organization";
        Guid? widgetId = null;
        if (page == "widgets") _runtime?.TryConsumeWidgetNavigation(out widgetId);
        if (_settingsBridge is { } bridge) bridge.Launcher.Open(page, legacy, widgetId);
        else ShowLegacySettings(page ?? "general", widgetId);
    }

    private void ShowLegacySettings(string page, Guid? widgetId = null)
    {
        if (page == "ai")
        {
            OpenAiOrganizationWorkbench();
            return;
        }
        if (_window is null) return;
        if (page == "widgets") _runtime?.QueueWidgetNavigation(widgetId);
        _window.NavigateTo(page);
        if (_window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        _window.AppWindow.Show();
        _window.Activate();
    }

    internal void Shutdown()
    {
        _settingsBridge?.Dispose();
        _settingsBridge = null;
        _aiOrganizationWindow?.Close();
        _aiOrganizationWindow = null;
        TryDisposeRuntime("Shutdown");
        DisposeInstanceResources();
        Exit();
    }

    private void TryDisposeRuntime(string context)
    {
        if (Interlocked.Exchange(ref _runtimeDisposed, 1) != 0)
        {
            return;
        }

        try
        {
            _runtime?.Dispose();
        }
        catch (Exception exception)
        {
            AppDiagnostic.Error($"Runtime disposal failed during {context}", exception);
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        var dispatcher = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("WinUI dispatcher queue is unavailable.");
        services.AddSingleton(_ => new CrabDeskRuntime(action =>
            dispatcher.TryEnqueue(() => action()), AcrylicBlurFactory.CreateFactory));
        services.AddSingleton<ICrabDeskService, CrabDeskService>();
        services.AddSingleton<IInfoBarService, InfoBarService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IBackdropService, BackdropService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton(serviceProvider => new DesktopItemIconSourceFactory(
            dispatcher,
            serviceProvider.GetRequiredService<CrabDeskRuntime>().IconProvider));
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IFilePickerService, FilePickerService>();
        services.AddSingleton<IFontCatalogService, SystemFontCatalogService>();
        services.AddSingleton<MainWindow>();
        services.AddTransient<GeneralViewModel>();
        services.AddTransient<AboutViewModel>();
        services.AddTransient<HotkeysViewModel>();
        services.AddTransient<BackupViewModel>();
        services.AddTransient<OrganizationViewModel>();
        services.AddTransient<AiClassificationViewModel>();
        services.AddTransient<AppearanceViewModel>();
        services.AddTransient<BoxesViewModel>();
        services.AddTransient<DiagnosticsViewModel>();
    }

    private void StartCommandListeners(CrabDeskRuntime runtime, DispatcherQueue dispatcher)
    {
        StartListener(_activateEvent!, dispatcher, () => OpenSettings());
        StartListener(_exitEvent!, dispatcher, Shutdown);
        StartListener(_organizeEvent!, dispatcher, () => runtime.SmartOrganize());
        StartListener(_aiOrganizeEvent!, dispatcher, () => OpenSettings("ai"));
        StartListener(_createBoxEvent!, dispatcher, () => CreateBoxFromContext(runtime));
        StartListener(_reconnectEvent!, dispatcher, () => _ = runtime.ReconnectDesktopAsync());
        StartListener(_refreshDesktopEvent!, dispatcher, runtime.RequestDesktopRefresh);
        foreach (var (key, handle) in _settingsEvents)
        {
            StartListener(handle, dispatcher, () =>
            {
                if (key == ("widgets", false)) runtime.OpenWidgetEditor();
                else OpenSettings(key.Page, key.Legacy);
            });
        }
        StartListener(_undoOrganizationEvent!, dispatcher, runtime.UndoLastOrganization);
    }

    internal void OpenAiOrganizationWorkbench()
    {
        if (_aiOrganizationWindow is null)
        {
            _aiOrganizationWindow = new AiOrganizationWindow();
            _aiOrganizationWindow.Closed += (_, _) => _aiOrganizationWindow = null;
        }

        if (_aiOrganizationWindow.AppWindow.Presenter is OverlappedPresenter
            {
                State: OverlappedPresenterState.Minimized
            } presenter)
        {
            presenter.Restore();
        }

        _aiOrganizationWindow.AppWindow.Show();
        _aiOrganizationWindow.Activate();
    }

    private static void CreateBoxFromContext(CrabDeskRuntime runtime)
    {
        if (DesktopContextMenuPositionStore.TryConsume(out var position))
        {
            runtime.AddBoxAtScreenPoint(position.X, position.Y);
            return;
        }

        runtime.AddBox();
    }

    private void StartListener(EventWaitHandle handle, DispatcherQueue dispatcher, Action action)
    {
        // Keep the thread pool available for pipe requests during cold startup.
        _commandListeners.Add(ThreadPool.RegisterWaitForSingleObject(handle, (_, _) =>
            dispatcher.TryEnqueue(() =>
            {
                if (_runtimeDisposed == 0) action();
            }), null, Timeout.Infinite, executeOnlyOnce: false));
    }

    private static void SignalExistingInstance(string eventName)
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(eventName);
            handle.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
        }
    }

    private static string GetCommandEventName(
        bool exit,
        bool organize,
        bool aiOrganize,
        bool createBox,
        bool reconnect,
        bool refreshDesktop,
        bool showSettings,
        bool legacySettings,
        string settingsPage,
        bool undoOrganization)
    {
        if (exit) return @"Local\CrabDesk.Exit";
        if (organize) return @"Local\CrabDesk.Organize";
        if (aiOrganize) return legacySettings ? SettingsEvent("ai", true) : @"Local\CrabDesk.AiOrganize";
        if (createBox) return @"Local\CrabDesk.CreateBox";
        if (reconnect) return @"Local\CrabDesk.Reconnect";
        if (refreshDesktop) return @"Local\CrabDesk.RefreshDesktop";
        if (showSettings) return SettingsEvent(settingsPage, legacySettings);
        if (undoOrganization) return @"Local\CrabDesk.UndoOrganization";
        return @"Local\CrabDesk.Activate";
    }

    private static string SettingsEvent(string page, bool legacy)
    {
        var target = page == "general" ? "Settings" : char.ToUpperInvariant(page[0]) + page[1..];
        return @"Local\CrabDesk." + (legacy ? "Legacy" : "") + target;
    }

    private static string? GetArgumentValue(IReadOnlyList<string> arguments, string name)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (string.Equals(arguments[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return arguments[index + 1];
            }
        }
        return null;
    }

    private void StartSettingsPipeServer(CrabDeskRuntime runtime, DispatcherQueue dispatcher)
    {
        try
        {
            var adapter = new SettingsRuntime(runtime,
                () => new SettingsCapabilities(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000),
                    GetService<IFontCatalogService>().FontFamilies),
                GetService<IThemeService>().Apply);
            _settingsBridge = new SettingsRuntimeBridge(runtime, adapter, action => dispatcher.TryEnqueue(() => action()), ShowLegacySettings);
        }
        catch (Exception exception)
        {
            AppDiagnostic.Error("Settings pipe failed to start", exception);
        }
    }

    private void DisposeInstanceResources()
    {
        foreach (var listener in _commandListeners) listener.Unregister(null);
        _commandListeners.Clear();
        _activateEvent?.Dispose();
        _exitEvent?.Dispose();
        _organizeEvent?.Dispose();
        _aiOrganizeEvent?.Dispose();
        _createBoxEvent?.Dispose();
        _reconnectEvent?.Dispose();
        _refreshDesktopEvent?.Dispose();
        foreach (var handle in _settingsEvents.Values) handle.Dispose();
        _undoOrganizationEvent?.Dispose();
        if (_ownsSingleInstanceMutex)
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        _singleInstanceMutex?.Dispose();
        _services.Dispose();
    }
}
