using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

/// <summary>All state transitions run on the host UI dispatcher.</summary>
internal sealed class SettingsWindowLauncher(
    string executable,
    string pipeName,
    Func<SettingsEventEnvelope, bool> publish,
    Action<Action> dispatch,
    Action<string, Guid?> showLegacy) : IDisposable
{
    private Process? _process;
    internal event Action? WindowClosed;
    internal event Action<int>? WindowStarted;
    internal string? PresentedPage { get; private set; }
    private bool _ready;
    private bool _disposed;
    private string? _pendingPage;
    private Guid? _pendingWidgetId;
    private long _requestId;
    private CancellationTokenSource? _timeout;

    internal static string Executable => Path.Combine(AppContext.BaseDirectory, "settings", "CrabDesk.Settings.exe");

    internal IntPtr WindowHandle
    {
        get
        {
            _process?.Refresh();
            return _process?.MainWindowHandle ?? IntPtr.Zero;
        }
    }

    public void Open(string? page = null, bool legacy = false, Guid? widgetId = null)
    {
        if (_disposed) return;
        var route = string.IsNullOrWhiteSpace(page) ? "general" : page.Trim().ToLowerInvariant();
        if (legacy || !SettingsCommandHandler.Routes.Contains(route))
        {
            if (_pendingPage is not null) StopWindow();
            showLegacy(route, widgetId);
            return;
        }

        _pendingPage = route;
        _pendingWidgetId = route == "widgets" ? widgetId : null;
        _requestId++;
        try
        {
            if (_process is null || _process.HasExited)
            {
                ReleaseProcess();
                if (!File.Exists(executable))
                {
                    Fallback("settings executable missing");
                    return;
                }

                var start = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(executable)!
                };
                start.Environment["CRABDESK_SETTINGS_PIPE"] = pipeName;
                start.Environment["CRABDESK_SETTINGS_MANAGED"] = "1";
                var process = Process.Start(start) ?? throw new InvalidOperationException("Settings launch failed.");
                _process = process;
                WindowStarted?.Invoke(process.Id);
                process.Exited += (_, _) => dispatch(() => OnExited(process));
                process.EnableRaisingEvents = true;
            }

            AllowSetForegroundWindow(_process.Id);
            CancelTimeout();
            _timeout = new CancellationTokenSource();
            _ = WatchPresentationAsync(_requestId, _ready ? 3 : 10, _timeout.Token);
            SendNavigation();
        }
        catch (Exception error)
        {
            Fallback(error.GetType().Name);
        }
    }

    private async Task WatchPresentationAsync(long id, int seconds, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancellation).ConfigureAwait(false);
            dispatch(() =>
            {
                if (_requestId == id && _pendingPage is not null)
                    Fallback(_ready ? "window presentation timed out" : "window handshake timed out");
            });
        }
        catch (OperationCanceledException) { }
    }

    public void SendNavigation()
    {
        if (!_ready || _pendingPage is null) return;
        publish(new SettingsEventEnvelope
        {
            Event = "navigate",
            Data = new { page = _pendingPage, requestId = _requestId, widgetId = _pendingWidgetId }
        });
    }

    public SettingsResponseEnvelope? Handle(SettingsRequestEnvelope request)
    {
        if (request.Method is not ("window.ready" or "window.presented" or "window.openLegacy"))
            return null;

        var args = request.Params;
        var invalid = new SettingsResponseEnvelope
        {
            Id = request.Id,
            Error = new SettingsProtocolError("invalidParams", "设置窗口请求无效。")
        };
        if (_disposed || args.ValueKind != JsonValueKind.Object) return invalid;
        if (request.Method == "window.openLegacy")
        {
            if (!args.TryGetProperty("page", out var value) || value.ValueKind != JsonValueKind.String)
                return invalid;
            var page = value.GetString();
            if (page is not ("organization" or "ai"))
                return invalid;
            showLegacy(page, null);
        }
        else
        {
            if (_process is null || !TryReadNumber(args, "pid", out var pid) || pid != _process.Id)
                return invalid;
            if (request.Method == "window.ready")
            {
                if (!TryReadNumber(args, "protocolVersion", out var version) ||
                    version != SettingsCommandHandler.ProtocolVersion)
                {
                    Fallback("unsupported settings protocol");
                    return invalid;
                }
                _ready = true;
                SendNavigation();
            }
            else
            {
                if (!_ready || !TryReadNumber(args, "requestId", out var id)) return invalid;
                if (id == _requestId)
                {
                    if (!args.TryGetProperty("page", out var page) || page.ValueKind != JsonValueKind.String ||
                        page.GetString() != _pendingPage) return invalid;
                    PresentedPage = _pendingPage;
                    _pendingPage = null;
                    _pendingWidgetId = null;
                    CancelTimeout();
                }
            }
        }
        return new SettingsResponseEnvelope { Id = request.Id, Result = true };
    }

    private static bool TryReadNumber(JsonElement args, string name, out long number)
    {
        number = 0;
        return args.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out number);
    }

    private void OnExited(Process process)
    {
        if (!ReferenceEquals(process, _process)) return;
        ReleaseProcess();
        if (_pendingPage is not null) Fallback("settings exited before showing the window");
    }

    private void Fallback(string reason)
    {
        var page = _pendingPage;
        var widgetId = _pendingWidgetId;
        StopWindow();
        if (page is null || _disposed) return;
        DiagnosticLog.Info($"Settings unavailable page={page} reason={reason}");
        showLegacy(page, widgetId);
    }

    private void CancelTimeout()
    {
        _timeout?.Cancel();
        _timeout?.Dispose();
        _timeout = null;
    }

    private void ReleaseProcess()
    {
        _ready = false;
        PresentedPage = null;
        if (_process is not null) WindowClosed?.Invoke();
        _process?.Dispose();
        _process = null;
    }

    private void StopWindow()
    {
        _pendingPage = null;
        _pendingWidgetId = null;
        CancelTimeout();
        try
        {
            if (_process is null || _process.HasExited) return;
            if (!publish(new SettingsEventEnvelope { Event = "shutdown", Data = new { } }))
                _process.CloseMainWindow();
            if (_disposed && !_process.WaitForExit(1200))
                _process.CloseMainWindow();
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            DiagnosticLog.Info($"Settings window closed during cleanup: {error.GetType().Name}");
        }
        finally
        {
            ReleaseProcess();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopWindow();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
