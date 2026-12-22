using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Tests;

/// <summary>
/// Exercises the real transport: a NamedPipeServerStream served by
/// <see cref="SettingsPipeServer"/> and a NamedPipeClientStream speaking the
/// same length-prefixed frames the Tauri shell will use.
/// </summary>
public sealed class SettingsPipeServerTests
{
    [Fact]
    public async Task HelloRoundTripsOverThePipe()
    {
        await using var host = new PipeHost();
        await using var client = await host.ConnectAsync();

        await SendAsync(client, Request("h1", "hello", new { protocolVersions = new[] { 1 } }));
        var response = await ReadResponseAsync(client);

        Assert.Equal("response", response.GetProperty("type").GetString());
        Assert.Equal("h1", response.GetProperty("id").GetString());
        var result = response.GetProperty("result");
        Assert.Equal(1, result.GetProperty("protocolVersion").GetInt32());
        Assert.Equal("session-pipe", result.GetProperty("sessionId").GetString());
        Assert.False(response.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task UnsupportedMethodReturnsAnErrorEnvelope()
    {
        await using var host = new PipeHost();
        await using var client = await host.ConnectAsync();

        await SendAsync(client, Request("h2", "settings.setEverything"));
        var response = await ReadResponseAsync(client);

        Assert.Equal("h2", response.GetProperty("id").GetString());
        var error = response.GetProperty("error");
        Assert.Equal("unsupportedMethod", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task MalformedJsonIsAnsweredInsteadOfDropped()
    {
        await using var host = new PipeHost();
        await using var client = await host.ConnectAsync();

        await WriteFrameAsync(client, Encoding.UTF8.GetBytes("{ not json"));
        var response = await ReadResponseAsync(client);

        Assert.Equal("invalidRequest", response.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task ServerAcceptsANewClientAfterTheFirstDisconnects()
    {
        await using var host = new PipeHost();

        var first = await host.ConnectAsync();
        await SendAsync(first, Request("a", "settings.get"));
        _ = await ReadResponseAsync(first);
        await first.DisposeAsync();

        await using var second = await host.ConnectAsync();
        await SendAsync(second, Request("b", "settings.get"));
        var response = await ReadResponseAsync(second);

        Assert.Equal("b", response.GetProperty("id").GetString());
        Assert.Equal(7L, response.GetProperty("result").GetProperty("revision").GetInt64());
    }

    [Fact]
    public async Task PublishOnlyReportsSuccessWhileAClientIsConnected()
    {
        await using var host = new PipeHost();
        var envelope = new SettingsEventEnvelope
        {
            Data = SettingsSnapshot.Capture(new AppSettings()) with { Revision = 9 },
        };

        Assert.False(host.Server.Publish(envelope));

        await using var events = await host.ConnectEventsAsync();
        await WaitForAsync(() => host.Server.HasEventClient, "事件客户端未连上");
        Assert.True(host.Server.Publish(envelope));

        var pushed = await ReadResponseAsync(events);
        Assert.Equal("event", pushed.GetProperty("type").GetString());
        Assert.Equal("settings.changed", pushed.GetProperty("event").GetString());
        Assert.Equal(9L, pushed.GetProperty("data").GetProperty("revision").GetInt64());
    }

    [Fact]
    public async Task IdleEventClientCanDisconnectAndReopenWithoutLosingTheFirstChange()
    {
        await using var host = new PipeHost();
        await using (var first = await host.ConnectEventsAsync())
        {
            await WaitForAsync(() => host.Server.HasEventClient, "First subscriber unavailable");
        }
        await WaitForAsync(() => !host.Server.HasEventClient, "Idle subscriber still attached");
        await using var second = await host.ConnectEventsAsync();
        await WaitForAsync(() => host.Server.HasEventClient, "Second subscriber unavailable");
        Assert.True(host.Server.Publish(new SettingsEventEnvelope
        {
            Event = SettingsEventNames.DesktopChanged,
            Data = new DesktopStatusSnapshot(true, false, new("registered", "disabled", "conflict"))
        }));
        var pushed = await ReadResponseAsync(second);
        Assert.Equal("desktop.changed", pushed.GetProperty("event").GetString());
        Assert.True(pushed.GetProperty("data").GetProperty("connected").GetBoolean());
    }

    private static async Task WaitForAsync(Func<bool> condition, string message)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException(message);
    }

    private static SettingsRequestEnvelope Request(string id, string method, object? parameters = null) =>
        new()
        {
            Id = id,
            Method = method,
            // A default JsonElement cannot be serialized, so absent params are
            // sent as JSON null, which the handler already treats as "missing".
            Params = JsonSerializer.SerializeToElement(parameters, SettingsProtocolJson.Options),
        };

    private static Task SendAsync(Stream stream, SettingsRequestEnvelope request)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(request, SettingsProtocolJson.Options);
        return WriteFrameAsync(stream, payload);
    }

    private static Task WriteFrameAsync(Stream stream, byte[] payload) =>
        SettingsFrameCodec.WriteFrameAsync(stream, payload);

    private static async Task<JsonElement> ReadResponseAsync(Stream stream)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var payload = await SettingsFrameCodec.ReadFrameAsync(stream, timeout.Token);
        Assert.NotNull(payload);
        return JsonDocument.Parse(payload!).RootElement.Clone();
    }

    /// <summary>Pipe server wired to a handler with fixed, predictable answers.</summary>
    private sealed class PipeHost : IAsyncDisposable
    {
        private readonly string _pipeName = $"CrabDesk.Settings.test.{Guid.NewGuid():N}";

        public PipeHost()
        {
            Server = new SettingsPipeServer(_pipeName, Handle);
            Server.Start();
        }

        public SettingsPipeServer Server { get; }

        private static SettingsResponseEnvelope Handle(SettingsRequestEnvelope request) =>
            request.Method switch
            {
                SettingsProtocolMethods.Hello => new SettingsResponseEnvelope
                {
                    Id = request.Id,
                    Result = new HelloResult(1, "session-pipe", SettingsCommandHandler.Routes, new(false, [])),
                },
                SettingsProtocolMethods.SettingsGet => new SettingsResponseEnvelope
                {
                    Id = request.Id,
                    Result = SettingsSnapshot.Capture(new AppSettings()) with { Revision = 7 },
                },
                _ => new SettingsResponseEnvelope
                {
                    Id = request.Id,
                    Error = new SettingsProtocolError("unsupportedMethod", $"不支持的方法：{request.Method}。"),
                },
            };

        public async Task<NamedPipeClientStream> ConnectAsync()
        {
            return await ConnectPipeAsync(_pipeName, PipeDirection.InOut);
        }

        /// <summary>Attaches to the server-to-client event pipe.</summary>
        public async Task<NamedPipeClientStream> ConnectEventsAsync()
        {
            return await ConnectPipeAsync(
                SettingsPipeServer.EventPipeName(_pipeName),
                PipeDirection.In);
        }

        private static async Task<NamedPipeClientStream> ConnectPipeAsync(
            string name,
            PipeDirection direction)
        {
            var client = new NamedPipeClientStream(".", name, direction, PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await client.ConnectAsync(timeout.Token);
            return client;
        }

        public ValueTask DisposeAsync() => Server.DisposeAsync();
    }
}
