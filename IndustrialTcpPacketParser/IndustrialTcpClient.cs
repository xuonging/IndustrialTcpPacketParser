using System.Net.Sockets;

namespace IndustrialTcpPacketParser;

public sealed class IndustrialTcpClient : IIndustrialTcpClient
{
    private readonly IndustrialTcpClientOptions _options;
    private readonly PacketDecoder _decoder;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private bool _connectedNotified;
    private bool _disconnectRequested;
    private bool _disposed;

    public IndustrialTcpClient(IndustrialTcpClientOptions options)
    {
        options.Validate();
        _options = options;
        _decoder = new PacketDecoder(maxBodyLength: options.MaxBodyLength);
        _decoder.PacketParsed += (_, e) => PacketReceived?.Invoke(this, e);
        _decoder.DecodeWarning += (_, warning) => Warning?.Invoke(this, warning);
    }

    public bool IsConnected => _client?.Connected == true;

    public event EventHandler<TcpClientStateChangedEventArgs>? ConnectionStateChanged;

    public event EventHandler<TcpPacketReceivedEventArgs>? PacketReceived;

    public event EventHandler<string>? Warning;

    public event EventHandler<Exception>? Error;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsConnected)
            {
                return;
            }

            _disconnectRequested = false;
            _decoder.Clear();

            TcpClient client = new()
            {
                NoDelay = _options.NoDelay,
                ReceiveBufferSize = _options.ReceiveBufferSize,
                SendBufferSize = _options.ReceiveBufferSize
            };

            using CancellationTokenSource timeoutCts =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.ConnectTimeout);

            await client.ConnectAsync(_options.Host, _options.Port, timeoutCts.Token)
                .ConfigureAwait(false);

            _client = client;
            _stream = client.GetStream();
            _receiveCts = new CancellationTokenSource();
            _receiveTask = ReceiveLoopAsync(_stream, _receiveCts.Token);
            NotifyConnectionState(connected: true);
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex);
            throw;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _disconnectRequested = true;
            await StopReceiveLoopAsync().ConfigureAwait(false);

            _stream?.Dispose();
            _client?.Dispose();
            _stream = null;
            _client = null;
            _decoder.Clear();

            NotifyConnectionState(connected: false);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task SendAsync(TcpPacket packet, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(packet);

        byte[] data = PacketEncoder.Encode(packet);

        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            NetworkStream stream = _stream ??
                throw new InvalidOperationException("TCP client is not connected.");

            using CancellationTokenSource timeoutCts =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.SendTimeout);

            await stream.WriteAsync(data, timeoutCts.Token).ConfigureAwait(false);
            await stream.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex);
            throw;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        _disposed = true;
        _lifecycleLock.Dispose();
        _sendLock.Dispose();
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[_options.ReceiveBufferSize];

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                int count = await stream.ReadAsync(buffer, cancellationToken)
                    .ConfigureAwait(false);

                if (count == 0)
                {
                    break;
                }

                _decoder.Receive(buffer.AsSpan(0, count));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested || _disconnectRequested)
        {
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex);
        }
        finally
        {
            if (!_disconnectRequested)
            {
                NotifyConnectionState(connected: false);
            }
        }
    }

    private void NotifyConnectionState(bool connected, Exception? exception = null)
    {
        if (_connectedNotified == connected && exception is null)
        {
            return;
        }

        _connectedNotified = connected;
        ConnectionStateChanged?.Invoke(this, new TcpClientStateChangedEventArgs(connected, exception));
    }

    private async Task StopReceiveLoopAsync()
    {
        CancellationTokenSource? cts = _receiveCts;
        Task? task = _receiveTask;

        _receiveCts = null;
        _receiveTask = null;

        if (cts is null)
        {
            return;
        }

        await cts.CancelAsync().ConfigureAwait(false);
        _stream?.Dispose();

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        cts.Dispose();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
