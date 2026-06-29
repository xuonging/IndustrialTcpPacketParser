using System.Net;
using System.Net.Sockets;
using System.Text;
using IndustrialTcpPacketParser;

const int port = 15055;

using CancellationTokenSource appCts = new();
Task serverTask = RunDemoServerAsync(port, appCts.Token);

await Task.Delay(300);

await using IIndustrialTcpClient client = new IndustrialTcpClient(
    new IndustrialTcpClientOptions
    {
        Host = "127.0.0.1",
        Port = port,
        ReceiveBufferSize = 1024,
        MaxBodyLength = 1024 * 1024,
        NoDelay = true
    });

client.ConnectionStateChanged += (_, e) =>
{
    Console.WriteLine(e.Connected ? "CLIENT connected" : "CLIENT disconnected");
};

client.Warning += (_, warning) =>
{
    Console.WriteLine($"CLIENT warning: {warning}");
};

client.Error += (_, error) =>
{
    Console.WriteLine($"CLIENT error: {error.Message}");
};

client.PacketReceived += (_, e) =>
{
    string text = Encoding.UTF8.GetString(e.Packet.Body);
    Console.WriteLine(
        $"CLIENT packet Version={e.Packet.Version}, Command=0x{e.Packet.Command:X2}, BodyLength={e.Packet.BodyLength}, Body=\"{text}\"");
};

await client.ConnectAsync();

if (args.Contains("--auto", StringComparer.OrdinalIgnoreCase))
{
    await Task.Delay(TimeSpan.FromSeconds(2), appCts.Token);
    await client.SendAsync(new TcpPacket(
        Version: 1,
        Command: 0x20,
        Body: Encoding.UTF8.GetBytes("Auto client request")));
    await Task.Delay(TimeSpan.FromSeconds(1), appCts.Token);
    await client.DisconnectAsync();
    appCts.Cancel();

    try
    {
        await serverTask;
    }
    catch (OperationCanceledException)
    {
    }

    return;
}

Console.WriteLine();
Console.WriteLine("Press Enter to send a client packet to server.");
Console.WriteLine("Type 'exit' then Enter to quit.");
Console.WriteLine();

while (true)
{
    Console.Write("> ");
    string? line = Console.ReadLine();
    if (string.Equals(line, "exit", StringComparison.OrdinalIgnoreCase))
    {
        break;
    }

    string payload = string.IsNullOrWhiteSpace(line)
        ? $"Hello from client at {DateTime.Now:HH:mm:ss.fff}"
        : line;

    await client.SendAsync(new TcpPacket(
        Version: 1,
        Command: 0x20,
        Body: Encoding.UTF8.GetBytes(payload)));
}

await client.DisconnectAsync();
appCts.Cancel();

try
{
    await serverTask;
}
catch (OperationCanceledException)
{
}

static async Task RunDemoServerAsync(int port, CancellationToken cancellationToken)
{
    TcpListener listener = new(IPAddress.Loopback, port);
    listener.Start();
    Console.WriteLine($"SERVER listening on 127.0.0.1:{port}");

    try
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
        Console.WriteLine("SERVER accepted client");

        await using NetworkStream stream = client.GetStream();
        PacketDecoder serverDecoder = new();

        serverDecoder.PacketParsed += async (_, e) =>
        {
            string request = Encoding.UTF8.GetString(e.Packet.Body);
            Console.WriteLine($"SERVER packet Command=0x{e.Packet.Command:X2}, Body=\"{request}\"");

            byte[] response = PacketEncoder.Encode(new TcpPacket(
                Version: 1,
                Command: 0x21,
                Body: Encoding.UTF8.GetBytes($"ACK: {request}")));

            await stream.WriteAsync(response, cancellationToken);
        };

        Task receiveTask = Task.Run(async () =>
        {
            byte[] buffer = new byte[512];

            while (!cancellationToken.IsCancellationRequested)
            {
                int count = await stream.ReadAsync(buffer, cancellationToken);
                if (count == 0)
                {
                    break;
                }

                serverDecoder.Receive(buffer.AsSpan(0, count));
            }
        }, cancellationToken);

        await SendStickyAndFragmentedFramesAsync(stream, cancellationToken);
        await receiveTask;
    }
    finally
    {
        listener.Stop();
    }
}

static async Task SendStickyAndFragmentedFramesAsync(
    NetworkStream stream,
    CancellationToken cancellationToken)
{
    byte[] frameA = PacketEncoder.Encode(new TcpPacket(
        Version: 1,
        Command: 0x10,
        Body: Encoding.UTF8.GetBytes("Frame A sent in two parts")));

    byte[] frameB = PacketEncoder.Encode(new TcpPacket(
        Version: 1,
        Command: 0x11,
        Body: Encoding.UTF8.GetBytes("Frame B and C are sticky")));

    byte[] frameC = PacketEncoder.Encode(new TcpPacket(
        Version: 1,
        Command: 0x12,
        Body: Encoding.UTF8.GetBytes("Frame C follows immediately")));

    byte[] noise = [0x12, 0x34, 0xAA, 0x99, 0x88];

    Console.WriteLine("SERVER sends noise bytes");
    await stream.WriteAsync(noise, cancellationToken);
    await stream.FlushAsync(cancellationToken);
    await Task.Delay(100, cancellationToken);

    Console.WriteLine("SERVER sends Frame A in two parts");
    await stream.WriteAsync(frameA.AsMemory(0, 5), cancellationToken);
    await stream.FlushAsync(cancellationToken);
    await Task.Delay(200, cancellationToken);
    await stream.WriteAsync(frameA.AsMemory(5), cancellationToken);
    await stream.FlushAsync(cancellationToken);
    await Task.Delay(100, cancellationToken);

    Console.WriteLine("SERVER sends Frame B + Frame C as one sticky block");
    byte[] sticky = new byte[frameB.Length + frameC.Length];
    frameB.CopyTo(sticky, 0);
    frameC.CopyTo(sticky, frameB.Length);
    await stream.WriteAsync(sticky, cancellationToken);
    await stream.FlushAsync(cancellationToken);
}
