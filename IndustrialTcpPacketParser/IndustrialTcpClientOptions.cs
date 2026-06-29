namespace IndustrialTcpPacketParser;

public sealed class IndustrialTcpClientOptions
{
    public required string Host { get; init; }

    public int Port { get; init; }

    public int ReceiveBufferSize { get; init; } = 4096;

    public int MaxBodyLength { get; init; } = ProtocolConstants.DefaultMaxBodyLength;

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(3);

    public bool NoDelay { get; init; } = true;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            throw new ArgumentException("Host cannot be empty.", nameof(Host));
        }

        if (Port is <= 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(Port));
        }

        if (ReceiveBufferSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ReceiveBufferSize));
        }

        if (MaxBodyLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxBodyLength));
        }

        if (ConnectTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ConnectTimeout));
        }

        if (SendTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(SendTimeout));
        }
    }
}
