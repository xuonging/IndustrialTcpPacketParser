namespace IndustrialTcpPacketParser;

public interface IIndustrialTcpClient : IAsyncDisposable
{
    bool IsConnected { get; }

    event EventHandler<TcpClientStateChangedEventArgs>? ConnectionStateChanged;

    event EventHandler<TcpPacketReceivedEventArgs>? PacketReceived;

    event EventHandler<string>? Warning;

    event EventHandler<Exception>? Error;

    Task ConnectAsync(CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task SendAsync(TcpPacket packet, CancellationToken cancellationToken = default);
}
