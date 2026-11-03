namespace YhLibrary.Framing.Tests;

[TestClass]
public sealed class FrameReadResultTests
{
    [TestMethod]
    public void Incomplete_HasNullPayloadAndZeroConsumed()
    {
        var result = FrameReadResult.Incomplete;
        Assert.IsNull(result.Payload);
        Assert.AreEqual(0, result.Consumed);
        Assert.IsFalse(result.IsComplete);
    }

    [TestMethod]
    public void Complete_PreservesPayloadReferenceAndConsumed()
    {
        var payload = new byte[] { 0x01, 0x02 };
        var result = FrameReadResult.Complete(payload, consumed: 5);

        Assert.AreSame(payload, result.Payload);
        Assert.AreEqual(5, result.Consumed);
        Assert.IsTrue(result.IsComplete);
    }
}
