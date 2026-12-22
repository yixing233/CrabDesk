using System.Buffers.Binary;
using System.Text;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Tests;

public sealed class SettingsFrameCodecTests
{
    private static byte[] Payload(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task RoundTripsASingleFrame()
    {
        var stream = new MemoryStream();
        await SettingsFrameCodec.WriteFrameAsync(stream, Payload("{\"a\":1}"));
        stream.Position = 0;

        var frame = await SettingsFrameCodec.ReadFrameAsync(stream);

        Assert.NotNull(frame);
        Assert.Equal("{\"a\":1}", Encoding.UTF8.GetString(frame!));
    }

    [Fact]
    public async Task ReadsConsecutiveFramesInOrderThenReportsEndOfStream()
    {
        var stream = new MemoryStream();
        await SettingsFrameCodec.WriteFrameAsync(stream, Payload("first"));
        await SettingsFrameCodec.WriteFrameAsync(stream, Payload("second"));
        stream.Position = 0;

        Assert.Equal("first", Encoding.UTF8.GetString((await SettingsFrameCodec.ReadFrameAsync(stream))!));
        Assert.Equal("second", Encoding.UTF8.GetString((await SettingsFrameCodec.ReadFrameAsync(stream))!));
        Assert.Null(await SettingsFrameCodec.ReadFrameAsync(stream));
    }

    [Fact]
    public async Task ReassemblesAFrameFromChunkedReads()
    {
        var stream = new MemoryStream();
        await SettingsFrameCodec.WriteFrameAsync(stream, Payload("chunked-payload"));

        var frame = await SettingsFrameCodec.ReadFrameAsync(new ChunkedStream(stream.ToArray(), 3));

        Assert.Equal("chunked-payload", Encoding.UTF8.GetString(frame!));
    }

    [Fact]
    public async Task EmptyStreamIsCleanEndOfStream()
    {
        Assert.Null(await SettingsFrameCodec.ReadFrameAsync(new MemoryStream()));
    }

    [Fact]
    public async Task PartialHeaderIsReportedAsTruncated()
    {
        var stream = new MemoryStream([0x10, 0x00]);

        var error = await Assert.ThrowsAsync<SettingsProtocolException>(() =>
            SettingsFrameCodec.ReadFrameAsync(stream));

        Assert.Equal("frameHeaderTruncated", error.Code);
    }

    [Fact]
    public async Task PartialBodyIsReportedAsTruncated()
    {
        var stream = new MemoryStream();
        await SettingsFrameCodec.WriteFrameAsync(stream, Payload("abcdefgh"));
        var truncated = new MemoryStream(stream.ToArray()[..^3]);

        var error = await Assert.ThrowsAsync<SettingsProtocolException>(() =>
            SettingsFrameCodec.ReadFrameAsync(truncated));

        Assert.Equal("frameBodyTruncated", error.Code);
    }

    [Fact]
    public async Task OversizedLengthIsRejectedBeforeTheBodyIsRead()
    {
        var header = new byte[SettingsFrameCodec.HeaderBytes];
        BinaryPrimitives.WriteInt32LittleEndian(header, SettingsFrameCodec.MaxFrameBytes + 1);

        var error = await Assert.ThrowsAsync<SettingsProtocolException>(() =>
            SettingsFrameCodec.ReadFrameAsync(new MemoryStream(header)));

        Assert.Equal("frameTooLarge", error.Code);
    }

    [Fact]
    public async Task ZeroLengthFrameIsRejected()
    {
        var error = await Assert.ThrowsAsync<SettingsProtocolException>(() =>
            SettingsFrameCodec.ReadFrameAsync(new MemoryStream(new byte[SettingsFrameCodec.HeaderBytes])));

        Assert.Equal("frameLengthInvalid", error.Code);
    }

    [Fact]
    public async Task FrameAtTheSizeLimitRoundTrips()
    {
        var payload = new byte[SettingsFrameCodec.MaxFrameBytes];
        payload[^1] = 0x7F;
        var stream = new MemoryStream();

        await SettingsFrameCodec.WriteFrameAsync(stream, payload);
        stream.Position = 0;
        var frame = await SettingsFrameCodec.ReadFrameAsync(stream);

        Assert.Equal(payload.Length, frame!.Length);
        Assert.Equal(0x7F, frame[^1]);
    }

    [Fact]
    public async Task WriteRejectsPayloadsAboveTheLimitWithoutWritingAnything()
    {
        var stream = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            SettingsFrameCodec.WriteFrameAsync(stream, new byte[SettingsFrameCodec.MaxFrameBytes + 1]));

        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task CancellationIsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SettingsFrameCodec.ReadFrameAsync(new MemoryStream(), cancellation.Token));
    }

    /// <summary>Returns at most <c>chunkSize</c> bytes per read to exercise partial reads.</summary>
    private sealed class ChunkedStream(byte[] data, int chunkSize) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return ValueTask.FromCanceled<int>(cancellationToken);
            }

            var count = Math.Min(Math.Min(chunkSize, buffer.Length), data.Length - _position);
            if (count <= 0)
            {
                return ValueTask.FromResult(0);
            }

            data.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return ValueTask.FromResult(count);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
