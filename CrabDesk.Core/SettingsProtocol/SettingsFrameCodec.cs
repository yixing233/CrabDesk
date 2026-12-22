using System.Buffers.Binary;

namespace CrabDesk.Core.SettingsProtocol;

/// <summary>
/// A framing or field-level failure that the peer must see as a protocol
/// error instead of a transport crash.
/// </summary>
public sealed class SettingsProtocolException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Length-prefixed frames on a named pipe: four little-endian bytes followed by
/// a UTF-8 JSON body. The length is validated before the body buffer is
/// allocated so a hostile or broken peer cannot request a huge allocation.
/// </summary>
public static class SettingsFrameCodec
{
    public const int MaxFrameBytes = 1024 * 1024;
    public const int HeaderBytes = 4;

    /// <summary>
    /// Reads one frame. Returns <c>null</c> when the peer closed the pipe
    /// between frames; a partial header or body is an error, not end of stream.
    /// </summary>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var header = new byte[HeaderBytes];
        var headerRead = await ReadUpToAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (headerRead == 0)
        {
            return null;
        }

        if (headerRead < HeaderBytes)
        {
            throw new SettingsProtocolException(
                "frameHeaderTruncated",
                $"帧头只读到 {headerRead}/{HeaderBytes} 字节。");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0)
        {
            throw new SettingsProtocolException("frameLengthInvalid", $"帧长度无效：{length}。");
        }

        if (length > MaxFrameBytes)
        {
            throw new SettingsProtocolException(
                "frameTooLarge",
                $"帧长度 {length} 超过上限 {MaxFrameBytes}。");
        }

        var payload = new byte[length];
        var bodyRead = await ReadUpToAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        if (bodyRead < length)
        {
            throw new SettingsProtocolException(
                "frameBodyTruncated",
                $"帧正文只读到 {bodyRead}/{length} 字节。");
        }

        return payload;
    }

    public static async Task WriteFrameAsync(
        Stream stream,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (payload.Length <= 0)
        {
            throw new ArgumentException("帧正文不能为空。", nameof(payload));
        }

        if (payload.Length > MaxFrameBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(payload),
                payload.Length,
                $"帧长度不能超过 {MaxFrameBytes} 字节。");
        }

        var header = new byte[HeaderBytes];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ReadUpToAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer[total..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
