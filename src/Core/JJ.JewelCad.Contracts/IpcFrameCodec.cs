using System.IO;

namespace JJ.JewelCad.Contracts;

/// <summary>Four-byte big-endian length-prefix helpers shared by both named-pipe ends.</summary>
public static class IpcFrameCodec
{
    public const int LengthPrefixBytes = 4;

    public static byte[] CreateLengthPrefix(int payloadLength)
    {
        if (payloadLength < 1) throw new ArgumentOutOfRangeException(nameof(payloadLength));
        var length = (uint)payloadLength;
        return new[]
        {
            (byte)(length >> 24),
            (byte)(length >> 16),
            (byte)(length >> 8),
            (byte)length
        };
    }

    public static int ReadLengthPrefix(byte[] prefix, int maximumMessageBytes)
    {
        if (prefix is null) throw new ArgumentNullException(nameof(prefix));
        if (prefix.Length != LengthPrefixBytes) throw new InvalidDataException("IPC frame prefix must be exactly four bytes.");
        if (maximumMessageBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumMessageBytes));

        var unsignedLength = ((uint)prefix[0] << 24) |
                             ((uint)prefix[1] << 16) |
                             ((uint)prefix[2] << 8) |
                             prefix[3];
        if (unsignedLength < 1 || unsignedLength > maximumMessageBytes || unsignedLength > int.MaxValue)
            throw new InvalidDataException("IPC frame length is outside the configured limit.");
        return (int)unsignedLength;
    }
}
