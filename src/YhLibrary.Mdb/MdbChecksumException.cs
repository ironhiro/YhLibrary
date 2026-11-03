namespace YhLibrary.Mdb;

public sealed class MdbChecksumException : Exception
{
    public MdbChecksumException(byte received, byte expected)
        : base($"MDB checksum mismatch: received 0x{received:X2}, expected 0x{expected:X2}")
    {
        Received = received;
        Expected = expected;
    }

    public byte Received { get; }

    public byte Expected { get; }
}
