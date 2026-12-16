using System.Buffers.Binary;
using System.IO;
using System.Text.Json;

namespace RedroConnect.Host.Services;

public static class LanProtocolCodec
{
    public const int MaximumFrameLength = 16 * 1024;
    public const int MaximumBinaryFrameLength = 4 * 1024 * 1024;

    public static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var length = await ReadLengthAsync(stream, MaximumFrameLength, cancellationToken).ConfigureAwait(false);
        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }

    public static async Task WriteFrameAsync<T>(Stream stream, T message, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        if (payload.Length is <= 0 or > MaximumFrameLength)
            throw new InvalidDataException("Invalid protocol frame length.");
        await WriteLengthAsync(stream, payload.Length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<byte[]> ReadBinaryFrameAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var length = await ReadLengthAsync(stream, MaximumBinaryFrameLength, cancellationToken).ConfigureAwait(false);
        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }

    public static async Task WriteBinaryFrameAsync(Stream stream, byte[] payload, CancellationToken cancellationToken = default)
    {
        if (payload is null || payload.Length is <= 0 or > MaximumBinaryFrameLength)
            throw new InvalidDataException("Invalid binary frame length.");
        await WriteLengthAsync(stream, payload.Length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ReadLengthAsync(Stream stream, int maximum, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is <= 0 || length > maximum)
            throw new InvalidDataException("Invalid protocol frame length.");
        return length;
    }

    private static async Task WriteLengthAsync(Stream stream, int length, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (count == 0)
                throw new EndOfStreamException();
            offset += count;
        }
    }
}
