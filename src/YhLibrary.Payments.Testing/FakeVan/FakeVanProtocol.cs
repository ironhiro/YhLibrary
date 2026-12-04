using System.Globalization;
using System.Text;
using YhLibrary.Framing;

namespace YhLibrary.Payments.Testing.FakeVan;

/// <summary>
/// 시뮬레이터 전용 가상 VAN 전문. 2바이트 길이 프리픽스 + ASCII 필드를 '|'로 구분.
/// <code>
/// 요청: PAY|orderId|amount|currency|method|installment
///       CAN|transactionId|amount|currency|approvalNumber
///       QRY|orderId
/// 응답: WAIT|message                     (진행 상태, 0개 이상)
///       OK|transactionId|approvalNumber|yyyyMMddHHmmss
///       NG|code|message
///       CX|transactionId                 (취소 완료)
///       NF|orderId                       (조회 결과 없음)
/// </code>
/// </summary>
public static class FakeVanProtocol
{
    public const char Separator = '|';
    public const string TimestampFormat = "yyyyMMddHHmmss";

    public static IFrameCodec CreateCodec() => new LengthPrefixedFrameCodec(prefixLength: 2, bigEndian: true);

    public static byte[] Encode(params string[] fields)
    {
        foreach (var field in fields)
        {
            if (field.Contains(Separator)) throw new ArgumentException($"field '{field}' contains the separator '{Separator}'");
        }

        return Encoding.ASCII.GetBytes(string.Join(Separator, fields));
    }

    public static string[] Decode(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty) throw new FormatException("empty FakeVan frame");
        foreach (var b in payload)
        {
            if (b is < 0x20 or > 0x7E) throw new FormatException($"FakeVan frame contains non-printable byte 0x{b:X2}");
        }

        return Encoding.ASCII.GetString(payload).Split(Separator);
    }

    public static string FormatTimestamp(DateTimeOffset value) =>
        value.ToString(TimestampFormat, CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.ParseExact(value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
}
