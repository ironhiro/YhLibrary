namespace YhLibrary.Mdb;

public static class MdbChecksum
{
    public static byte Calculate(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var b in bytes) sum += b;
        return (byte)(sum & 0xFF);
    }

    public static byte Calculate(byte address, ReadOnlySpan<byte> data)
    {
        var sum = (int)address;
        foreach (var b in data) sum += b;
        return (byte)(sum & 0xFF);
    }
}
