using System.Buffers;
using System.Buffers.Binary;
using System.Text.Json;

namespace CompanyGuard.Contracts;

/// <summary>Thrown when a frame is larger than the protocol allows.</summary>
public sealed class FrameTooLargeException(int length, int maximum)
    : Exception($"Frame of {length} bytes exceeds the {maximum} byte limit.")
{
    public int Length { get; } = length;
    public int Maximum { get; } = maximum;
}

/// <summary>
/// Length-prefixed framing used on the service-to-notifier named pipe.
/// Each frame is a 4-byte big-endian length followed by that many UTF-8 bytes of JSON.
/// A clean end of stream is reported as <c>null</c> by <see cref="ReadFrameAsync"/>.
/// </summary>
public static class PipeFraming
{
    /// <summary>Upper bound for one frame. A notification is small; anything larger is a protocol error.</summary>
    public const int MaxFrameBytes = 64 * 1024;

    public static async Task WriteFrameAsync(Stream stream, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (payload.Length > MaxFrameBytes)
        {
            throw new FrameTooLargeException(payload.Length, MaxFrameBytes);
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one frame. Returns <c>null</c> when the peer closed the stream between frames.
    /// Throws <see cref="EndOfStreamException"/> when the peer closed inside a frame.
    /// </summary>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var header = new byte[4];
        var read = await ReadAtLeastAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < 4)
        {
            throw new EndOfStreamException("The pipe closed inside a frame header.");
        }

        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 0 || length > MaxFrameBytes)
        {
            throw new FrameTooLargeException(length, MaxFrameBytes);
        }

        if (length == 0)
        {
            return [];
        }

        var payload = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var received = await ReadAtLeastAsync(stream, payload.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            if (received < length)
            {
                throw new EndOfStreamException("The pipe closed inside a frame payload.");
            }

            return payload.AsSpan(0, length).ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(payload);
        }
    }

    private static async Task<int> ReadAtLeastAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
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

/// <summary>JSON codec shared by the service and the notifier, so both sides cannot drift.</summary>
public static class PipeMessages
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize<T>(T message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    public static T? Deserialize<T>(ReadOnlySpan<byte> payload) => JsonSerializer.Deserialize<T>(payload, Options);
}
