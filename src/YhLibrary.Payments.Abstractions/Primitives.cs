namespace YhLibrary.Payments;

/// <summary>
/// 결제수단 식별자. enum 대신 열린 값 타입이라 라이브러리 재컴파일 없이 새 수단을 추가할 수 있다.
/// 소문자로 정규화되므로 비교는 대소문자를 무시한다.
/// </summary>
public readonly record struct PaymentMethodId
{
    public PaymentMethodId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim().ToLowerInvariant();
    }

    public string Value { get; }

    public static readonly PaymentMethodId Card = new("card");
    public static readonly PaymentMethodId QrCode = new("qr");
    public static readonly PaymentMethodId Cash = new("cash");
    public static readonly PaymentMethodId Transit = new("transit");

    public override string ToString() => Value;
}

/// <summary>ISO 3166-1 alpha-2 국가 코드. 대문자로 정규화.</summary>
public readonly record struct RegionCode
{
    public RegionCode(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Length != 2 || !char.IsAsciiLetter(normalized[0]) || !char.IsAsciiLetter(normalized[1]))
        {
            throw new ArgumentException($"'{value}' is not an ISO 3166-1 alpha-2 code.", nameof(value));
        }

        Value = normalized;
    }

    public string Value { get; }

    public static readonly RegionCode KR = new("KR");
    public static readonly RegionCode JP = new("JP");
    public static readonly RegionCode US = new("US");

    public override string ToString() => Value;
}

public enum PaymentMode
{
    /// <summary>단말기·현금기 등 현장 장비 (Serial / TCP / MDB).</summary>
    Offline,

    /// <summary>온라인 PG (HTTP).</summary>
    Online,
}

/// <summary>
/// 금액. 소수점 오차를 피하려고 최소 화폐 단위(KRW·JPY = 1원/1엔, USD = 1센트)의 정수로 보관한다.
/// </summary>
public readonly record struct Money
{
    public Money(long minorUnits, string currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minorUnits);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        var normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length != 3)
        {
            throw new ArgumentException($"'{currency}' is not an ISO 4217 code.", nameof(currency));
        }

        MinorUnits = minorUnits;
        Currency = normalized;
    }

    public long MinorUnits { get; }

    /// <summary>ISO 4217 통화 코드 (KRW, JPY, USD …).</summary>
    public string Currency { get; }

    public static Money Krw(long won) => new(won, "KRW");

    public override string ToString() => $"{MinorUnits} {Currency}";
}
