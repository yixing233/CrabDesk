using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

internal sealed class SettingsRuntimeBridge : IDisposable
{
    private readonly CrabDeskRuntime _runtime;
    private readonly SettingsRuntime _adapter;
    private readonly Func<Action, bool> _dispatcher;
    private readonly SettingsCommandHandler _commands;
    private readonly SettingsWorkspace _workspace;
    private readonly SettingsMaintenance _maintenance;
    private readonly SettingsOrganization _organization;
    private readonly SettingsPipeServer _pipe;
    public SettingsWindowLauncher Launcher { get; }
    private long _publishedRevision;
    private DesktopStatusSnapshot? _publishedStatus;
    private int _refreshQueued;
    private bool _handlingRequest;
    private bool _disposed;

    public SettingsRuntimeBridge(CrabDeskRuntime runtime, SettingsRuntime adapter, Func<Action, bool> dispatcher,
        Action<string, Guid?> showLegacy)
    {
        _runtime = runtime;
        _adapter = adapter;
        _dispatcher = dispatcher;
        _commands = new SettingsCommandHandler(() => runtime.State.Settings, runtime.SetIconSkinStyle,
            Guid.NewGuid().ToString("N"), adapter);
        var name = Environment.GetEnvironmentVariable("CRABDESK_SETTINGS_PIPE");
        if (string.IsNullOrWhiteSpace(name)) name = $"{SettingsPipeServer.DefaultPipeName}.{Guid.NewGuid():N}";
        _pipe = new SettingsPipeServer(name, DispatchAsync);
        Launcher = new SettingsWindowLauncher(SettingsWindowLauncher.Executable, name, _pipe.Publish,
            action => _dispatcher(() => action()), showLegacy);
        Launcher.WindowStarted += pid => runtime.SettingsProcessId = (uint)pid;
        Launcher.WindowClosed += () => runtime.SettingsProcessId = 0;
        _workspace = new SettingsWorkspace(runtime, () => SettingsPicker.PickFolderAsync(Launcher.WindowHandle));
        _maintenance = new SettingsMaintenance(runtime, () => Launcher.WindowHandle);
        Launcher.WindowClosed += _maintenance.Disconnect;
        _organization = new SettingsOrganization(runtime);
        Launcher.WindowClosed += _organization.Disconnect;
        _pipe.EventClientConnected += OnConnected;
        _runtime.Changed += OnChanged;
        _pipe.Start();
    }

    private Task<SettingsResponseEnvelope> DispatchAsync(SettingsRequestEnvelope request)
    {
        var completion = new TaskCompletionSource<SettingsResponseEnvelope>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcher(async () =>
        {
            if (_disposed)
            {
                completion.TrySetCanceled();
                return;
            }

            _handlingRequest = true;
            try
            {
                var group = request.Method.Split('.', 2)[0];
                var response = group switch
                {
                    _ when _organization.Running && request.Method is "backup.restore" or "backup.import"
                        or "backup.migrate" or "backup.importCoodesker" or "about.reset" =>
                        new SettingsResponseEnvelope { Id = request.Id, Error = new("busy", "请先完成或取消 AI 整理。") },
                    "backup" or "about" or "operation" or "diagnostics" => await _maintenance.HandleAsync(request),
                    _ when _maintenance.ChangingLayout && group != "window" && request.Method is not
                        (SettingsProtocolMethods.Hello or SettingsProtocolMethods.SettingsGet or SettingsProtocolMethods.DesktopStatus
                        or "boxes.list" or "widgets.list" or "widgets.monitors") =>
                        new SettingsResponseEnvelope { Id = request.Id, Error = new("busy", "布局正在恢复，请稍后再修改设置。") },
                    "organization" or "ai" => await _organization.HandleAsync(request),
                    "boxes" or "widgets" => await _workspace.HandleAsync(request),
                    _ => Launcher.Handle(request) ?? await _commands.HandleAsync(request)
                };
                completion.TrySetResult(response);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
            finally
            {
                _handlingRequest = false;
                PublishChanges();
            }
        }))
        {
            completion.TrySetException(new InvalidOperationException("无法把设置请求调度到 UI 线程。"));
        }
        return completion.Task;
    }

    private void OnConnected() => _dispatcher(() =>
    {
        Launcher.SendNavigation();
        _publishedRevision = 0;
        _publishedStatus = null;
        PublishChanges();
    });

    private void OnChanged(object? sender, EventArgs args)
    {
        if (!_pipe.HasEventClient || Interlocked.Exchange(ref _refreshQueued, 1) != 0) return;
        _dispatcher(() =>
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
            PublishChanges();
            if (!_disposed) _pipe.Publish(new SettingsEventEnvelope { Event = "workspace.changed", Data = new { } });
        });
    }

    private void PublishChanges()
    {
        if (_disposed || _handlingRequest || !_pipe.HasEventClient) return;
        var snapshot = _commands.Snapshot();
        if (snapshot.Revision != _publishedRevision &&
            _pipe.Publish(new SettingsEventEnvelope { Data = snapshot }))
            _publishedRevision = snapshot.Revision;

        var status = _adapter.DesktopStatus;
        if (status != _publishedStatus && _pipe.Publish(new SettingsEventEnvelope
        {
            Event = SettingsEventNames.DesktopChanged,
            Data = status
        }))
            _publishedStatus = status;
    }

    public void Dispose()
    {
        _disposed = true;
        _runtime.Changed -= OnChanged;
        _pipe.EventClientConnected -= OnConnected;
        _maintenance.Disconnect();
        _organization.Disconnect();
        Launcher.Dispose();
        _pipe.Dispose();
    }
}
