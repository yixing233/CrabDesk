using CrabDesk.Core;

namespace CrabDesk.Runtime;

internal sealed class FloatingFileShelves : IDisposable
{
    private readonly CrabDeskRuntime _runtime;
    private readonly Action<Action> _beginInvoke;

    internal FloatingFileShelves(CrabDeskRuntime runtime, Action<Action> beginInvoke)
    {
        _runtime = runtime;
        _beginInvoke = beginInvoke;
        runtime.Changed += FileShelvesChanged;
        ReconcileFileShelves();
    }

    internal IReadOnlyCollection<FileShelfWindow> Windows => _fileShelfWindows.Values;

    private readonly Dictionary<Guid, FileShelfWindow> _fileShelfWindows = [];
    private bool _fileShelfRefreshQueued, _closingFileShelves;

    private void FileShelvesChanged(object? sender, EventArgs args)
    {
        if (_closingFileShelves || _fileShelfRefreshQueued) return;
        _fileShelfRefreshQueued = true;
        _beginInvoke(() => { _fileShelfRefreshQueued = false; ReconcileFileShelves(); });
    }

    private void ReconcileFileShelves()
    {
        if (_closingFileShelves) return;
        var widgets = _runtime.State.Widgets.Where(widget => widget.Kind == DesktopWidgetKind.FileShelf && widget.FileShelfFloating.Enabled).ToArray();
        foreach (var (id, window) in _fileShelfWindows.ToArray())
            if (!widgets.Contains(window.Widget)) { _fileShelfWindows.Remove(id); window.Close(); }
        foreach (var widget in widgets)
        {
            if (_fileShelfWindows.TryGetValue(widget.Id, out var current))
            {
                current.RefreshShelf();
                continue;
            }
            try
            {
                var window = new FileShelfWindow(_runtime, widget);
                _fileShelfWindows.Add(widget.Id, window);
                window.FormClosed += (_, args) =>
                {
                    if (_fileShelfWindows.GetValueOrDefault(widget.Id) != window) return;
                    _fileShelfWindows.Remove(widget.Id);
                    if (args.CloseReason == System.Windows.Forms.CloseReason.UserClosing && !_closingFileShelves &&
                        _runtime.State.Widgets.Contains(widget) && widget.FileShelfFloating.Enabled)
                        _runtime.SetFileShelfFloating(widget, false, widget.FileShelfFloating.AutoHide);
                };
                window.Present();
            }
            catch (Exception exception)
            {
                if (_fileShelfWindows.Remove(widget.Id, out var failed)) failed.Dispose();
                DiagnosticLog.Error("Unable to show floating file shelf", exception);
            }
        }
    }

    public void Dispose()
    {
        _closingFileShelves = true;
        _runtime.Changed -= FileShelvesChanged;
        foreach (var window in _fileShelfWindows.Values.ToArray()) window.Close();
        _fileShelfWindows.Clear();
    }
}
