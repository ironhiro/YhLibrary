using System.Text.Json;
using System.Text.Json.Serialization;
using YhLibrary.Serial;

namespace YhLibrary.Payments.Configuration;

/// <summary>
/// 채널 설정. 장비가 바뀌면 코드가 아니라 이 값만 바뀐다. JSON에서는 <c>"type"</c> 필드로 종류를 구분한다.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SerialChannelOptions), "serial")]
[JsonDerivedType(typeof(TcpChannelOptions), "tcp")]
[JsonDerivedType(typeof(HttpChannelOptions), "http")]
public abstract record ChannelOptions
{
    public required string Name { get; init; }
}

public sealed record SerialChannelOptions : ChannelOptions
{
    public required SerialPortSettings Port { get; init; }
}

public sealed record TcpChannelOptions : ChannelOptions
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);
}

public sealed record HttpChannelOptions : ChannelOptions
{
    public required Uri BaseAddress { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>결제수단 하나 = 어떤 결제사로, 어떤 채널을 통해.</summary>
public sealed record PaymentMethodBinding
{
    public required string Method { get; init; }

    public required string Provider { get; init; }

    public required string Channel { get; init; }
}

public sealed record PaymentsOptions
{
    /// <summary>운영 국가. 지정하면 이 국가를 지원하지 않는 결제사 바인딩은 빌드 시 거부된다.</summary>
    public string? Region { get; init; }

    public IReadOnlyList<ChannelOptions> Channels { get; init; } = [];

    public IReadOnlyList<PaymentMethodBinding> Methods { get; init; } = [];

    public PaymentProcessorOptions Processor { get; init; } = new();

    public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

    public static PaymentsOptions FromJson(string json) =>
        JsonSerializer.Deserialize<PaymentsOptions>(json, JsonOptions)
        ?? throw new JsonException("payments configuration is empty");

    public static async Task<PaymentsOptions> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<PaymentsOptions>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
               ?? throw new JsonException($"payments configuration '{path}' is empty");
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

public sealed record PaymentProcessorOptions
{
    /// <summary>
    /// 결과가 <see cref="PaymentStatus.Unknown"/>이면 한 번 조회해서 확정을 시도한다. 기본 true.
    /// </summary>
    public bool QueryOnUnknown { get; init; } = true;
}
