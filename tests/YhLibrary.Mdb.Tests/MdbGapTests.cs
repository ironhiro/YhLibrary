using YhLibrary.Framing;

namespace YhLibrary.Mdb.Tests;

[TestClass]
public sealed class MdbFrameGapTests
{
    [TestMethod]
    public void ByteAddressConstructor_StoresAddressAndData()
    {
        var data = new byte[] { 0xAA, 0xBB };
        var frame = new MdbFrame(address: 0x42, data);

        Assert.AreEqual(0x42, frame.Address);
        CollectionAssert.AreEqual(data, frame.Data.ToArray());
    }

    [TestMethod]
    public void FromBytes_AcceptsMinimumTwoByteFrame()
    {
        // address=0x10, no data, checksum=0x10
        var frame = MdbFrame.FromBytes([0x10, 0x10]);
        Assert.AreEqual(0x10, frame.Address);
        Assert.AreEqual(0, frame.Data.Length);
    }

    [TestMethod]
    public void FromBytes_ThrowsOnEmptyBuffer()
    {
        Assert.ThrowsExactly<ArgumentException>(() => _ = MdbFrame.FromBytes(ReadOnlySpan<byte>.Empty));
    }

    [TestMethod]
    public void Equals_ReturnsFalseForDifferentAddress()
    {
        var a = new MdbFrame(0x08, new byte[] { 0x01 });
        var b = new MdbFrame(0x10, new byte[] { 0x01 });

        Assert.AreNotEqual(a, b);
        Assert.IsTrue(a != b);
    }

    [TestMethod]
    public void EqualsObject_HandlesNullAndOtherType()
    {
        var frame = new MdbFrame(0x08, new byte[] { 0x01 });

        Assert.IsFalse(frame.Equals(null));
        Assert.IsFalse(frame.Equals("not a frame"));
    }

    [TestMethod]
    public void EqualsObject_TrueForBoxedEqualFrame()
    {
        var frame = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });
        object boxed = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });

        Assert.IsTrue(frame.Equals(boxed));
    }

    [TestMethod]
    public void GetHashCode_EqualForEqualFrames()
    {
        var a = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });
        var b = new MdbFrame(0x08, new byte[] { 0x01, 0x02 });

        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
    }

    [TestMethod]
    public void OperatorNotEqual_FalseForEqualFrames()
    {
        var a = new MdbFrame(0x08, new byte[] { 0x01 });
        var b = new MdbFrame(0x08, new byte[] { 0x01 });

        Assert.IsFalse(a != b);
    }
}

[TestClass]
public sealed class MdbChecksumExceptionTests
{
    [TestMethod]
    public void Constructor_StoresReceivedAndExpected()
    {
        var ex = new MdbChecksumException(received: 0xAB, expected: 0xCD);

        Assert.AreEqual(0xAB, ex.Received);
        Assert.AreEqual(0xCD, ex.Expected);
    }

    [TestMethod]
    public void Message_ContainsBothChecksumValuesInHex()
    {
        var ex = new MdbChecksumException(received: 0xAB, expected: 0xCD);

        StringAssert.Contains(ex.Message, "0xAB");
        StringAssert.Contains(ex.Message, "0xCD");
    }

    [TestMethod]
    public void IsException()
    {
        Assert.IsInstanceOfType<Exception>(new MdbChecksumException(0x00, 0x00));
    }
}

[TestClass]
public sealed class MdbPeripheralAddressTests
{
    [TestMethod]
    public void ByteValuesMatchMdbSpec()
    {
        var expected = new Dictionary<MdbPeripheralAddress, byte>
        {
            [MdbPeripheralAddress.CoinChanger] = 0x08,
            [MdbPeripheralAddress.Cashless1] = 0x10,
            [MdbPeripheralAddress.CommunicationsGateway] = 0x18,
            [MdbPeripheralAddress.Display] = 0x20,
            [MdbPeripheralAddress.BillValidator] = 0x30,
            [MdbPeripheralAddress.EnergyManagement] = 0x40,
            [MdbPeripheralAddress.Cashless2] = 0x60,
            [MdbPeripheralAddress.UsdcValidator] = 0x70,
        };

        foreach (var (peripheral, value) in expected)
        {
            Assert.AreEqual(value, (byte)peripheral, $"{peripheral} expected 0x{value:X2}");
        }
    }
}

[TestClass]
public sealed class ConverterMdbTransportGapTests
{
    [TestMethod]
    public async Task SendAsync_AddressOnlyFrame_WritesAddressAndChecksum()
    {
        var stream = new DuplexStream();
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);

        await transport.SendAsync(new MdbFrame(MdbPeripheralAddress.CoinChanger, ReadOnlyMemory<byte>.Empty));

        // length(2) + address(0x08) + checksum(0x08)
        CollectionAssert.AreEqual(new byte[] { 0x02, 0x08, 0x08 }, stream.Written);
    }

    [TestMethod]
    public async Task SendAsync_PreCancelledToken_Throws()
    {
        var stream = new DuplexStream();
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(
            () => transport.SendAsync(new MdbFrame(0x08, ReadOnlyMemory<byte>.Empty), cts.Token));
    }

    [TestMethod]
    public async Task ReceiveAsync_PreCancelledToken_Throws()
    {
        var stream = new DuplexStream();
        var serial = new FramedStreamClient(stream, new LengthPrefixedFrameCodec(prefixLength: 1));
        var transport = new ConverterMdbTransport(serial);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => transport.ReceiveAsync(cts.Token));
    }
}
