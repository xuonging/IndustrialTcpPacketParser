using System.Buffers.Binary;
using System.Text;
using IndustrialTcpPacketParser;

var tests = new (string Name, Action Test)[]
{
    ("Decode complete packet", DecodeCompletePacket),
    ("Decode fragmented packet", DecodeFragmentedPacket),
    ("Decode sticky packets", DecodeStickyPackets),
    ("Recover after noise bytes", RecoverAfterNoiseBytes),
    ("Reject corrupted checksum", RejectCorruptedChecksum),
    ("Reject invalid body length and resync", RejectInvalidBodyLengthAndResync)
};

int passed = 0;
List<string> failures = new();

foreach ((string name, Action test) in tests)
{
    try
    {
        test();
        passed++;
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
        Console.WriteLine($"FAIL {name}: {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"Total: {tests.Length}, Passed: {passed}, Failed: {failures.Count}");

if (failures.Count > 0)
{
    Environment.ExitCode = 1;
}

static void DecodeCompletePacket()
{
    PacketDecoder decoder = new();
    List<TcpPacket> packets = CapturePackets(decoder);

    decoder.Receive(PacketEncoder.Encode(TextPacket(0x10, "hello")));

    AssertEqual(1, packets.Count, "packet count");
    AssertEqual(0x10, packets[0].Command, "command");
    AssertEqual("hello", Encoding.UTF8.GetString(packets[0].Body), "body");
}

static void DecodeFragmentedPacket()
{
    PacketDecoder decoder = new();
    List<TcpPacket> packets = CapturePackets(decoder);
    byte[] raw = PacketEncoder.Encode(TextPacket(0x11, "fragmented"));

    decoder.Receive(raw.AsSpan(0, 3));
    decoder.Receive(raw.AsSpan(3, 4));
    decoder.Receive(raw.AsSpan(7));

    AssertEqual(1, packets.Count, "packet count");
    AssertEqual("fragmented", Encoding.UTF8.GetString(packets[0].Body), "body");
}

static void DecodeStickyPackets()
{
    PacketDecoder decoder = new();
    List<TcpPacket> packets = CapturePackets(decoder);
    byte[] first = PacketEncoder.Encode(TextPacket(0x12, "first"));
    byte[] second = PacketEncoder.Encode(TextPacket(0x13, "second"));

    byte[] sticky = new byte[first.Length + second.Length];
    first.CopyTo(sticky, 0);
    second.CopyTo(sticky, first.Length);

    decoder.Receive(sticky);

    AssertEqual(2, packets.Count, "packet count");
    AssertEqual("first", Encoding.UTF8.GetString(packets[0].Body), "first body");
    AssertEqual("second", Encoding.UTF8.GetString(packets[1].Body), "second body");
}

static void RecoverAfterNoiseBytes()
{
    PacketDecoder decoder = new();
    List<TcpPacket> packets = CapturePackets(decoder);
    int warnings = 0;
    decoder.DecodeWarning += (_, _) => warnings++;

    byte[] raw = PacketEncoder.Encode(TextPacket(0x14, "clean"));
    byte[] mixed = [0x12, 0x34, 0xAA, 0x00, .. raw];

    decoder.Receive(mixed);

    AssertEqual(1, packets.Count, "packet count");
    AssertEqual("clean", Encoding.UTF8.GetString(packets[0].Body), "body");
    AssertTrue(warnings > 0, "warning should be raised");
}

static void RejectCorruptedChecksum()
{
    PacketDecoder decoder = new();
    List<TcpPacket> packets = CapturePackets(decoder);
    int warnings = 0;
    decoder.DecodeWarning += (_, _) => warnings++;

    byte[] bad = PacketEncoder.Encode(TextPacket(0x15, "bad"));
    bad[^1] ^= 0xFF;

    byte[] good = PacketEncoder.Encode(TextPacket(0x16, "good"));
    byte[] mixed = [.. bad, .. good];

    decoder.Receive(mixed);

    AssertEqual(1, packets.Count, "packet count");
    AssertEqual(0x16, packets[0].Command, "command");
    AssertEqual("good", Encoding.UTF8.GetString(packets[0].Body), "body");
    AssertTrue(warnings > 0, "warning should be raised");
}

static void RejectInvalidBodyLengthAndResync()
{
    PacketDecoder decoder = new(maxBodyLength: 16);
    List<TcpPacket> packets = CapturePackets(decoder);
    int warnings = 0;
    decoder.DecodeWarning += (_, _) => warnings++;

    byte[] invalid = new byte[ProtocolConstants.MinimumPacketSize];
    BinaryPrimitives.WriteUInt16BigEndian(invalid.AsSpan(0, 2), ProtocolConstants.Magic);
    invalid[2] = 1;
    invalid[3] = 0x20;
    BinaryPrimitives.WriteInt32BigEndian(invalid.AsSpan(4, 4), 1024);

    byte[] good = PacketEncoder.Encode(TextPacket(0x21, "resync"));
    byte[] mixed = [.. invalid, .. good];

    decoder.Receive(mixed);

    AssertEqual(1, packets.Count, "packet count");
    AssertEqual("resync", Encoding.UTF8.GetString(packets[0].Body), "body");
    AssertTrue(warnings > 0, "warning should be raised");
}

static TcpPacket TextPacket(byte command, string body)
{
    return new TcpPacket(Version: 1, Command: command, Body: Encoding.UTF8.GetBytes(body));
}

static List<TcpPacket> CapturePackets(PacketDecoder decoder)
{
    List<TcpPacket> packets = new();
    decoder.PacketParsed += (_, e) => packets.Add(e.Packet);
    return packets;
}

static void AssertEqual<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{name}: expected {expected}, actual {actual}");
    }
}

static void AssertTrue(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
