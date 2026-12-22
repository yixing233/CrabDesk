using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Channels;

namespace CrabDesk.Core.SettingsProtocol;

/// <summary>
/// Serves the settings protocol on a named pipe. One client at a time is
/// enough for the settings window, so a fresh pipe instance is created per
/// connection and the previous session is fully drained first.
/// </summary>
/// <remarks>
/// The request pipe is strictly request/response. The independent event pipe
/// pushes snapshots and monitors subscriber disconnects.
/// </remarks>
/// <remarks>
/// The handler runs on the pipe's background thread. Hosts that touch UI state
/// must marshal into their own dispatcher inside the handler instead of relying
/// on this class, because the host owns the ordering rules for reads and writes.
/// </remarks>
public sealed class SettingsPipeServer : IAsyncDisposable, IDisposable
{
    public const string DefaultPipeName = "CrabDesk.Settings.v1";

    private readonly string _pipeName;
    private readonly string _eventPipeName;
    private readonly Func<SettingsRequestEnvelope, Task<SettingsResponseEnvelope>> _handler;
    private volatile ChannelWriter<SettingsEventEnvelope>? _events;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _connectionGate = new();
    private Stream? _currentStream;
    private Task? _acceptLoop;
    private Task? _eventLoop;
    private bool _disposed;

    public SettingsPipeServer(
        string pipeName,
        Func<SettingsRequestEnvelope, SettingsResponseEnvelope> handler)
        : this(pipeName, request => Task.FromResult(handler(request)))
    {
        ArgumentNullException.ThrowIfNull(handler);
    }

    public SettingsPipeServer(
        string pipeName,
        Func<SettingsRequestEnvelope, Task<SettingsResponseEnvelope>> handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _pipeName = pipeName;
        _eventPipeName = EventPipeName(pipeName);
    }

    /// <summary>Event pipe name paired with a request pipe name.</summary>
    public static string EventPipeName(string requestPipeName) => $"{requestPipeName}.events";

    /// <summary>Starts accepting clients. Safe to call once; later calls are ignored.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_acceptLoop is not null)
        {
            return;
        }

        // Long-running: the loop lives as long as the host, not as long as a call.
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_shutdown.Token));
        _eventLoop = Task.Run(() => EventLoopAsync(_shutdown.Token));
    }

    /// <summary>True while a client is connected and can receive pushed events.</summary>
    public bool HasClient
    {
        get
        {
            lock (_connectionGate)
            {
                return _currentStream is not null;
            }
        }
    }

    /// <summary>True when a client is attached to the event pipe.</summary>
    public bool HasEventClient => _events is not null;
    public event Action? EventClientConnected;

    /// <summary>
    /// Queues a <c>settings.changed</c> event for the connected client. Returns
    /// false when nobody is listening, so callers can skip the work entirely.
    /// Never blocks the caller's thread.
    /// </summary>
    public bool Publish(SettingsEventEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return _events?.TryWrite(envelope) == true;
    }

    private async Task EventLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream events;
            try
            {
                events = new NamedPipeServerStream(
                    _eventPipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            }
            catch (IOException)
            {
                await DelayAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                await events.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                await SendEventsAsync(events, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // Client went away; wait for the next one.
            }
            finally
            {
                _events?.TryComplete();
                _events = null;
                await events.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task SendEventsAsync(Stream stream, CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<SettingsEventEnvelope>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        _events = channel.Writer;
        EventClientConnected?.Invoke();

        // No messages are expected from the subscriber. Observe EOF even when
        // settings are idle, so reopening the window can attach immediately.
        var disconnected = stream.ReadAsync(new byte[1], cancellationToken).AsTask();
        while (!disconnected.IsCompleted)
        {
            var available = channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
            if (await Task.WhenAny(disconnected, available).ConfigureAwait(false) == disconnected) break;
            if (!await available.ConfigureAwait(false)) return;
            while (channel.Reader.TryRead(out var envelope))
                await WriteMessageAsync(stream, envelope, cancellationToken).ConfigureAwait(false);
        }
        await disconnected.ConfigureAwait(false);
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.WriteThrough | PipeOptions.CurrentUserOnly);
            }
            catch (IOException)
            {
                // Another instance briefly owns the name; retry instead of dying.
                await DelayAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                lock (_connectionGate)
                {
                    _currentStream = server;
                }

                await ServeAsync(server, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                return;
            }
            catch (IOException)
            {
                // Client vanished mid-frame; the next iteration waits for a new one.
            }
            catch (SettingsProtocolException)
            {
                // Frame-level violation already reported to the client when possible.
            }
            finally
            {
                lock (_connectionGate)
                {
                    _currentStream = null;
                }

                await server.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task ServeAsync(Stream stream, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            byte[]? payload;
            try
            {
                payload = await SettingsFrameCodec
                    .ReadFrameAsync(stream, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (SettingsProtocolException)
            {
                // Framing is unrecoverable: the stream is no longer aligned.
                return;
            }

            if (payload is null)
            {
                return;
            }

            var response = await HandlePayloadAsync(payload).WaitAsync(cancellationToken).ConfigureAwait(false);
            await WriteMessageAsync(stream, response, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<SettingsResponseEnvelope> HandlePayloadAsync(byte[] payload)
    {
        SettingsRequestEnvelope? request = null;
        try
        {
            request = JsonSerializer.Deserialize<SettingsRequestEnvelope>(
                payload,
                SettingsProtocolJson.Options);
        }
        catch (JsonException)
        {
            return new SettingsResponseEnvelope
            {
                Id = string.Empty,
                Error = new SettingsProtocolError("invalidRequest", "请求不是有效的 JSON。"),
            };
        }

        if (request is null)
        {
            return new SettingsResponseEnvelope
            {
                Id = string.Empty,
                Error = new SettingsProtocolError("invalidRequest", "请求正文为空。"),
            };
        }

        try
        {
            return await _handler(request).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Never let a handler bug tear down the transport.
            return new SettingsResponseEnvelope
            {
                Id = request.Id,
                Error = new SettingsProtocolError("internalError", exception.Message),
            };
        }
    }

    private static Task WriteMessageAsync(
        Stream stream,
        object message,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, SettingsProtocolJson.Options);
        return SettingsFrameCodec.WriteFrameAsync(stream, payload, cancellationToken);
    }

    private static async Task DelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _shutdown.CancelAsync().ConfigureAwait(false);
        foreach (var loop in new[] { _acceptLoop, _eventLoop })
        {
            if (loop is null)
            {
                continue;
            }

            try
            {
                await loop.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Shutdown must never throw or hang the host.
            }
        }

        _shutdown.Dispose();
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
