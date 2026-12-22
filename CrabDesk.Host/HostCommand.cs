using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Host;

internal readonly record struct HostCommand(string Name, string? Page = null)
{
    internal static readonly HostCommand Exit = new("Exit");
    internal static readonly HostCommand Activate = new("Activate");
    internal static IEnumerable<HostCommand> All =>
        new[] { Activate, Exit, new("Organize"), new("AiOrganize"), new("CreateBox"), new("Reconnect"),
            new("RefreshDesktop"), new("UndoOrganization") }
        .Concat(SettingsCommandHandler.Routes.Select(Settings));

    internal static HostCommand Settings(string page) =>
        new(page == "general" ? "Settings" : char.ToUpperInvariant(page[0]) + page[1..], page);

    internal static HostCommand Parse(string[] args)
    {
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);
        if (Has("--exit") || Has("--exit-existing")) return Exit;
        if (Has("--organize")) return new("Organize");
        if (Has("--ai-organize")) return new("AiOrganize");
        if (Has("--create-box")) return new("CreateBox");
        if (Has("--reconnect")) return new("Reconnect");
        if (Has("--refresh-desktop")) return new("RefreshDesktop");
        if (Has("--show-widgets")) return Settings("widgets");
        if (Has("--show-settings") || Has("--legacy-settings"))
        {
            var index = Array.FindIndex(args, arg => arg.Equals("--show-settings", StringComparison.OrdinalIgnoreCase));
            var page = index >= 0 && index + 1 < args.Length ? args[index + 1].ToLowerInvariant() : "general";
            if (page == "diagnostics") page = "about";
            if (page == "smart-organization") page = "organization";
            return Settings(SettingsCommandHandler.Routes.Contains(page) ? page : "general");
        }
        if (Has("--undo-organization")) return new("UndoOrganization");
        return Activate;
    }

    internal bool ShowOnStartup(bool background, bool launchToTray) =>
        Page is not null || Name == "AiOrganize" || (this == Activate && !background && !launchToTray);
}

// Create the events before loading the desktop. Auto-reset events retain requests received during startup.
internal sealed class InstanceCommands : IDisposable
{
    private readonly Mutex _mutex;
    private readonly Dictionary<HostCommand, EventWaitHandle> _events = [];
    private readonly List<RegisteredWaitHandle> _waits = [];
    private bool _disposed;
    internal bool Primary { get; }
    internal const string Prefix = @"Local\CrabDesk.";

    internal InstanceCommands(HostCommand command, string prefix = Prefix)
    {
        _mutex = new Mutex(true, prefix + "SingleInstance", out var primary);
        Primary = primary;
        if (!primary)
        {
            for (var attempt = 0; attempt < 30; attempt++)
            {
                if (EventWaitHandle.TryOpenExisting(prefix + command.Name, out var signal))
                {
                    using (signal) signal.Set();
                    return;
                }
                Thread.Sleep(30);
            }
            return;
        }

        foreach (var route in HostCommand.All)
            _events.Add(route, new EventWaitHandle(false, EventResetMode.AutoReset, prefix + route.Name));
    }

    internal void Listen(Func<Action, bool> dispatch, Action<HostCommand> execute)
    {
        foreach (var (command, handle) in _events)
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(handle, (_, _) =>
                dispatch(() => { if (!_disposed) execute(command); }), null, Timeout.Infinite, false));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var wait in _waits) wait.Unregister(null);
        foreach (var handle in _events.Values) handle.Dispose();
        if (Primary) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
