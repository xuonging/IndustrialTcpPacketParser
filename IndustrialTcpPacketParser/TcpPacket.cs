namespace IndustrialTcpPacketParser;

public sealed record TcpPacket(
    byte Version,
    byte Command,
    byte[] Body)
{
    public int BodyLength => Body.Length;
}

public sealed class TcpPacketReceivedEventArgs : EventArgs
{
    public TcpPacketReceivedEventArgs(TcpPacket packet, byte[] rawPacket)
    {
        Packet = packet;
        RawPacket = rawPacket;
    }

    public TcpPacket Packet { get; }

    public byte[] RawPacket { get; }
}

public sealed class TcpClientStateChangedEventArgs : EventArgs
{
    public TcpClientStateChangedEventArgs(bool connected, Exception? exception = null)
    {
        Connected = connected;
        Exception = exception;
    }

    public bool Connected { get; }

    public Exception? Exception { get; }
}
