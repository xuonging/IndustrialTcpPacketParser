using System.Buffers.Binary;

namespace IndustrialTcpPacketParser;

public sealed class PacketDecoder
{
    private readonly int _maxBodyLength;
    private readonly int _maxPacketSize;
    private byte[] _buffer;
    private int _readIndex;
    private int _writeIndex;

    public PacketDecoder(
        int initialCapacity = 4096,
        int maxBodyLength = ProtocolConstants.DefaultMaxBodyLength)
    {
        if (maxBodyLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBodyLength));
        }

        _maxBodyLength = maxBodyLength;
        _maxPacketSize = ProtocolConstants.HeaderSize + maxBodyLength + ProtocolConstants.ChecksumSize;

        if (initialCapacity < ProtocolConstants.MinimumPacketSize)
        {
            initialCapacity = ProtocolConstants.MinimumPacketSize;
        }

        if (initialCapacity > _maxPacketSize)
        {
            throw new ArgumentOutOfRangeException(nameof(initialCapacity));
        }

        _buffer = new byte[initialCapacity];
    }

    public event EventHandler<TcpPacketReceivedEventArgs>? PacketParsed;

    public event EventHandler<string>? DecodeWarning;

    public int BufferedBytes => _writeIndex - _readIndex;

    public void Receive(ReadOnlySpan<byte> rawData)
    {
        if (rawData.IsEmpty)
        {
            return;
        }

        EnsureWritableSpace(rawData.Length);
        rawData.CopyTo(_buffer.AsSpan(_writeIndex));
        _writeIndex += rawData.Length;

        ParseAvailablePackets();
        CompactIfNecessary();
    }

    public void Clear()
    {
        _readIndex = 0;
        _writeIndex = 0;
    }

    private void ParseAvailablePackets()
    {
        while (true)
        {
            int available = _writeIndex - _readIndex;
            if (available < 2)
            {
                return;
            }

            ReadOnlySpan<byte> availableSpan = _buffer.AsSpan(_readIndex, available);
            int magicOffset = FindMagicHeader(availableSpan);

            if (magicOffset < 0)
            {
                PreservePossibleMagicPrefix(availableSpan);
                return;
            }

            if (magicOffset > 0)
            {
                DecodeWarning?.Invoke(this, $"Discarded {magicOffset} byte(s) before packet header.");
                _readIndex += magicOffset;
                available -= magicOffset;
            }

            if (available < ProtocolConstants.HeaderSize)
            {
                return;
            }

            ReadOnlySpan<byte> header = _buffer.AsSpan(_readIndex, ProtocolConstants.HeaderSize);
            int bodyLength = BinaryPrimitives.ReadInt32BigEndian(header.Slice(4, 4));

            if (bodyLength < 0 || bodyLength > _maxBodyLength)
            {
                DecodeWarning?.Invoke(this, $"Invalid body length {bodyLength}, resynchronizing.");
                _readIndex++;
                continue;
            }

            int totalPacketLength = ProtocolConstants.HeaderSize +
                bodyLength +
                ProtocolConstants.ChecksumSize;

            if (available < totalPacketLength)
            {
                return;
            }

            ReadOnlySpan<byte> fullPacket = _buffer.AsSpan(_readIndex, totalPacketLength);
            if (!ValidateChecksum(fullPacket))
            {
                DecodeWarning?.Invoke(this, "Checksum failed, resynchronizing from next byte.");
                _readIndex++;
                continue;
            }

            byte version = fullPacket[2];
            byte command = fullPacket[3];
            byte[] body = fullPacket
                .Slice(ProtocolConstants.HeaderSize, bodyLength)
                .ToArray();
            byte[] rawPacket = fullPacket.ToArray();

            _readIndex += totalPacketLength;
            PacketParsed?.Invoke(this, new TcpPacketReceivedEventArgs(
                new TcpPacket(version, command, body),
                rawPacket));
        }
    }

    private static int FindMagicHeader(ReadOnlySpan<byte> data)
    {
        for (int index = 0; index <= data.Length - 2; index++)
        {
            if (data[index] == 0xAA && data[index + 1] == 0x55)
            {
                return index;
            }
        }

        return -1;
    }

    private void PreservePossibleMagicPrefix(ReadOnlySpan<byte> availableSpan)
    {
        bool keepLastByte = availableSpan[^1] == 0xAA;

        if (keepLastByte)
        {
            _buffer[0] = 0xAA;
            _readIndex = 0;
            _writeIndex = 1;
        }
        else
        {
            _readIndex = 0;
            _writeIndex = 0;
        }

        DecodeWarning?.Invoke(this, "No packet header found, invalid data discarded.");
    }

    private static bool ValidateChecksum(ReadOnlySpan<byte> packet)
    {
        ReadOnlySpan<byte> content = packet.Slice(0, packet.Length - ProtocolConstants.ChecksumSize);
        ushort expected = BinaryPrimitives.ReadUInt16BigEndian(
            packet.Slice(packet.Length - ProtocolConstants.ChecksumSize, ProtocolConstants.ChecksumSize));
        ushort actual = Checksum.Sum16(content);
        return expected == actual;
    }

    private void EnsureWritableSpace(int incomingLength)
    {
        int bufferedLength = _writeIndex - _readIndex;
        if (bufferedLength + incomingLength > _maxPacketSize)
        {
            throw new InvalidOperationException($"Receive buffer exceeded {_maxPacketSize} byte(s).");
        }

        int tailSpace = _buffer.Length - _writeIndex;
        if (tailSpace >= incomingLength)
        {
            return;
        }

        Compact();

        tailSpace = _buffer.Length - _writeIndex;
        if (tailSpace >= incomingLength)
        {
            return;
        }

        int requiredLength = _writeIndex + incomingLength;
        int newCapacity = Math.Min(Math.Max(_buffer.Length * 2, requiredLength), _maxPacketSize);

        if (newCapacity < requiredLength)
        {
            throw new InvalidOperationException("Unable to expand receive buffer.");
        }

        Array.Resize(ref _buffer, newCapacity);
    }

    private void CompactIfNecessary()
    {
        if (_readIndex == _writeIndex)
        {
            _readIndex = 0;
            _writeIndex = 0;
            return;
        }

        if (_readIndex >= _buffer.Length / 2)
        {
            Compact();
        }
    }

    private void Compact()
    {
        int remaining = _writeIndex - _readIndex;
        if (remaining > 0 && _readIndex > 0)
        {
            Buffer.BlockCopy(_buffer, _readIndex, _buffer, 0, remaining);
        }

        _readIndex = 0;
        _writeIndex = remaining;
    }
}
