namespace YhLibrary.Framing;

public readonly struct FrameReadResult
{
    private FrameReadResult(byte[]? payload, int consumed)
    {
        Payload = payload;
        Consumed = consumed;
    }

    public byte[]? Payload { get; }

    public int Consumed { get; }

    public bool IsComplete => Payload is not null;

    public static FrameReadResult Incomplete { get; } = new(null, 0);

    public static FrameReadResult Complete(byte[] payload, int consumed) => new(payload, consumed);
}
