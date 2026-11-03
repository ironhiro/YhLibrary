namespace YhLibrary.Mdb;

public readonly struct MdbFrame : IEquatable<MdbFrame>
{
    public MdbFrame(byte address, ReadOnlyMemory<byte> data)
    {
        Address = address;
        Data = data;
    }

    public MdbFrame(MdbPeripheralAddress address, ReadOnlyMemory<byte> data)
        : this((byte)address, data)
    {
    }

    public byte Address { get; }

    public ReadOnlyMemory<byte> Data { get; }

    public byte Checksum => MdbChecksum.Calculate(Address, Data.Span);

    public byte[] ToBytes()
    {
        var bytes = new byte[1 + Data.Length + 1];
        bytes[0] = Address;
        Data.Span.CopyTo(bytes.AsSpan(1));
        bytes[^1] = Checksum;
        return bytes;
    }

    public static MdbFrame FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 2)
        {
            throw new ArgumentException("MDB frame must contain at least an address byte and a checksum byte", nameof(bytes));
        }

        var address = bytes[0];
        var data = bytes.Slice(1, bytes.Length - 2).ToArray();
        var receivedChecksum = bytes[^1];
        var expectedChecksum = MdbChecksum.Calculate(address, data);

        if (receivedChecksum != expectedChecksum)
        {
            throw new MdbChecksumException(receivedChecksum, expectedChecksum);
        }

        return new MdbFrame(address, data);
    }

    public bool Equals(MdbFrame other) =>
        Address == other.Address && Data.Span.SequenceEqual(other.Data.Span);

    public override bool Equals(object? obj) => obj is MdbFrame other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Address);
        foreach (var b in Data.Span) hash.Add(b);
        return hash.ToHashCode();
    }

    public static bool operator ==(MdbFrame left, MdbFrame right) => left.Equals(right);

    public static bool operator !=(MdbFrame left, MdbFrame right) => !left.Equals(right);
}
