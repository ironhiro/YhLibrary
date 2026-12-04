namespace YhLibrary.Payments;

public sealed record PaymentRequest
{
    /// <summary>가맹점 측 주문 번호. 재시도·조회·망취소에서 같은 거래를 식별하는 키.</summary>
    public required string OrderId { get; init; }

    public required Money Amount { get; init; }

    /// <summary>할부 개월. 0 = 일시불.</summary>
    public int Installment { get; init; }

    /// <summary>결제사별 추가 파라미터 (전문 필드, PG 옵션 등).</summary>
    public IReadOnlyDictionary<string, string> Extras { get; init; } = new Dictionary<string, string>();
}

public sealed record CancelRequest
{
    public required string TransactionId { get; init; }

    public required Money Amount { get; init; }

    /// <summary>원거래 승인번호. 오프라인 VAN 취소 전문에는 대부분 필요하다.</summary>
    public string? ApprovalNumber { get; init; }

    public string? Reason { get; init; }
}

public enum PaymentStatus
{
    Approved,
    Declined,
    Cancelled,

    /// <summary>온라인 2단계 결제: 사용자 인증(리다이렉트, QR 표시 등)이 필요. <see cref="PaymentResult.NextAction"/> 참고.</summary>
    RequiresAction,

    /// <summary>요청이 결제사에 도달하지 못한 것이 확실한 실패 (포트 열기 실패, 전송 전 오류).</summary>
    Failed,

    /// <summary>
    /// 요청은 보냈으나 응답을 못 받음. 승인됐을 수도 있으므로 조회 또는 망취소로 반드시 정리해야 한다.
    /// </summary>
    Unknown,
}

public sealed record PaymentAction(string Type, string Payload)
{
    public const string Redirect = "redirect";
    public const string DisplayQr = "display-qr";
}

public sealed record PaymentResult
{
    public required PaymentStatus Status { get; init; }

    public string? TransactionId { get; init; }

    public string? ApprovalNumber { get; init; }

    public string? ErrorCode { get; init; }

    public string? Message { get; init; }

    public PaymentAction? NextAction { get; init; }

    public DateTimeOffset? ApprovedAt { get; init; }

    /// <summary>결제사 응답 원문. 로그·분쟁 대응용.</summary>
    public ReadOnlyMemory<byte> RawResponse { get; init; }

    /// <summary>
    /// 요청한 작업이 성공했는지. 작업 종류를 구분하지 않으므로 <see cref="PaymentStatus.Cancelled"/>도 true다:
    /// 취소 요청의 결과를 볼 때만 의미가 맞다. 결제(Pay) 결과는 <c>Status == PaymentStatus.Approved</c>로 확인할 것.
    /// </summary>
    public bool IsSuccess => Status is PaymentStatus.Approved or PaymentStatus.Cancelled;

    public static PaymentResult Fail(string errorCode, string message) =>
        new() { Status = PaymentStatus.Failed, ErrorCode = errorCode, Message = message };

    public static PaymentResult Indeterminate(string message) =>
        new() { Status = PaymentStatus.Unknown, ErrorCode = PaymentErrorCodes.NoResponse, Message = message };
}

/// <summary>라이브러리가 직접 만드는 에러 코드. 결제사 고유 코드는 그대로 <see cref="PaymentResult.ErrorCode"/>에 실린다.</summary>
public static class PaymentErrorCodes
{
    public const string ChannelUnavailable = "YH_CHANNEL_UNAVAILABLE";
    public const string NoResponse = "YH_NO_RESPONSE";
    public const string ProtocolError = "YH_PROTOCOL_ERROR";
    public const string NotSupported = "YH_NOT_SUPPORTED";

    /// <summary>
    /// 조회했지만 해당 주문의 거래 기록이 없음. 상태는 <see cref="PaymentStatus.Unknown"/>과 함께 쓴다:
    /// 결제사가 아직 처리 중이거나 늦게 승인할 수 있으므로 미승인으로 확정하지 말고 재조회하거나 망취소한다.
    /// </summary>
    public const string NotFound = "YH_NOT_FOUND";
}
