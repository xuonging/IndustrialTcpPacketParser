namespace IndustrialTcpPacketParser;

public static class ProtocolConstants
{
    public const ushort Magic = 0xAA55;
    public const int HeaderSize = 8;
    public const int ChecksumSize = 2;
    public const int MinimumPacketSize = HeaderSize + ChecksumSize;
    public const int DefaultMaxBodyLength = 1024 * 1024;
}
