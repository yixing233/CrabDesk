using CrabDesk.Core;

namespace CrabDesk.Runtime;

// The request pipe is serial. Return the ID immediately so the next request
// can observe progress or cancel while the async work runs on the dispatcher.
internal sealed class SettingsOperation(string stage)
{
    private readonly CancellationTokenSource _cancellation = new();
    private string _status = "running";
    private string _stage = stage;
    private double? _percentage;
    private object? _result;
    private string? _error;
    private bool _canCancel = true;

    internal Guid Id { get; } = Guid.NewGuid();
    internal bool Running => _status == "running";
    internal CancellationToken Token => _cancellation.Token;

    internal object Snapshot() => new
    {
        Id, Status = _status, Stage = _stage, Percentage = _percentage,
        CanCancel = Running && _canCancel, Result = _result, Error = _error
    };

    internal void Report(UpdateDownloadProgress value)
    {
        if (!Running || !_canCancel) return;
        _stage = value.Stage;
        _percentage = value.TotalBytes > 0 ? value.Percentage : null;
    }

    internal void BeginApply()
    {
        Token.ThrowIfCancellationRequested();
        _canCancel = false;
        _stage = "正在应用布局";
    }

    internal void Cancel()
    {
        if (!Running || !_canCancel) return;
        _canCancel = false;
        _stage = "正在取消";
        _cancellation.Cancel();
    }

    internal async Task RunAsync(Func<SettingsOperation, Task<object>> execute)
    {
        try
        {
            var result = await execute(this);
            Token.ThrowIfCancellationRequested();
            _result = result;
            _status = "completed";
        }
        catch (OperationCanceledException)
        {
            _status = "cancelled";
        }
        catch (Exception exception)
        {
            _error = exception.Message;
            _status = "failed";
        }
        finally
        {
            _cancellation.Dispose();
        }
    }
}
