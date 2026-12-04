using System.Text;
using YhLibrary.Payments.Channels;

namespace YhLibrary.Payments.TestTool.Services;

public sealed record ResultRow(
    DateTime At,
    string Processor,
    string Operation,
    string OrderId,
    string Amount,
    PaymentStatus Status,
    string? TransactionId,
    string? ApprovalNumber,
    string? ErrorCode,
    string? Message,
    long ElapsedMs,
    IPaymentProcessor Source,
    Money? OriginalAmount)
{
    public string Time => At.ToString("HH:mm:ss.fff");

    /// <summary>원거래를 만든 처리기와 원금액을 알 때만 취소할 수 있다 (조회 행은 같은 주문의 결제 행에서 이어받는다).</summary>
    public bool CanCancel => Status == PaymentStatus.Approved && TransactionId is not null && OriginalAmount is not null;
}

public sealed record FrameRow(DateTime At, string Channel, string Direction, string Ascii, string Hex)
{
    public string Time => At.ToString("HH:mm:ss.fff");

    public string Arrow => Direction switch
    {
        "TX" or nameof(FrameDirection.Sent) => "→",
        _ => "←",
    };

    public static FrameRow From(string channel, string direction, ReadOnlySpan<byte> payload)
    {
        var ascii = new StringBuilder(payload.Length);
        foreach (var b in payload)
        {
            ascii.Append(b is >= 0x20 and <= 0x7E ? (char)b : '·');
        }

        return new FrameRow(DateTime.Now, channel, direction, ascii.ToString(), Convert.ToHexString(payload));
    }
}
