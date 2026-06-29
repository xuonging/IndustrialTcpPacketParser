namespace IndustrialTcpPacketParser;

public static class Checksum
{
    public static ushort Sum16(ReadOnlySpan<byte> data)
    {
        uint sum = 0;

        foreach (byte value in data)
        {
            sum += value;
        }

        return (ushort)(sum & 0xFFFF);
    }
}
