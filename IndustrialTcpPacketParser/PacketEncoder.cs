using System.Buffers.Binary;

namespace IndustrialTcpPacketParser;

public static class PacketEncoder
{
    public static byte[] Encode(TcpPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);

        if (packet.Body.Length > ProtocolConstants.DefaultMaxBodyLength)
        {
            throw new ArgumentOutOfRangeException(nameof(packet), "Body is too large.");
        }

        int totalLength = ProtocolConstants.HeaderSize +
            packet.Body.Length +
            ProtocolConstants.ChecksumSize;

        byte[] buffer = new byte[totalLength];
        Span<byte> span = buffer;

        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(0, 2), ProtocolConstants.Magic);
        span[2] = packet.Version;
        span[3] = packet.Command;
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(4, 4), packet.Body.Length);
        packet.Body.CopyTo(span.Slice(ProtocolConstants.HeaderSize, packet.Body.Length));

        ushort checksum = Checksum.Sum16(span.Slice(0, totalLength - ProtocolConstants.ChecksumSize));
        BinaryPrimitives.WriteUInt16BigEndian(
            span.Slice(totalLength - ProtocolConstants.ChecksumSize, ProtocolConstants.ChecksumSize),
            checksum);

        return buffer;
    }
}
