using YhLibrary.Framing;
using YhLibrary.Payments.Channels;

namespace YhLibrary.Payments;

/// <summary>
/// 결제사 구현 베이스. 결제수단별 핸들러를 <see cref="Register"/>로 등록하므로 switch가 없고,
/// <see cref="ProviderDescriptor.Methods"/>는 등록 내용에서 자동으로 만들어진다.
/// </summary>
public abstract class PaymentProviderBase : IPaymentProvider
{
    private readonly Dictionary<PaymentMethodId, Func<IPaymentMethod, IPaymentHandler>> _handlers = [];
    private readonly string _id;
    private readonly string _displayName;
    private readonly PaymentMode _mode;
    private readonly HashSet<RegionCode> _regions;
    private ProviderDescriptor? _descriptor;

    protected PaymentProviderBase(
        string id,
        PaymentMode mode,
        IEnumerable<RegionCode> regions,
        IFrameCodec? frameCodec = null,
        string? displayName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(regions);

        _id = id.Trim().ToLowerInvariant();
        _displayName = displayName ?? id;
        _mode = mode;
        _regions = [.. regions];
        FrameCodec = frameCodec;

        if (_regions.Count == 0) throw new ArgumentException("at least one region is required", nameof(regions));
        if (mode == PaymentMode.Offline && frameCodec is null)
        {
            throw new ArgumentException("offline providers must supply a frame codec", nameof(frameCodec));
        }
    }

    public IFrameCodec? FrameCodec { get; }

    public ProviderDescriptor Descriptor => _descriptor ??= new ProviderDescriptor
    {
        Id = _id,
        DisplayName = _displayName,
        Mode = _mode,
        Regions = _regions,
        Methods = _handlers.Keys.ToHashSet(),
    };

    /// <summary>생성자에서 호출한다. 같은 수단을 두 번 등록하면 예외.</summary>
    protected void Register(PaymentMethodId method, Func<IPaymentMethod, IPaymentHandler> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (_descriptor is not null)
        {
            throw new InvalidOperationException("handlers must be registered before Descriptor is read");
        }

        if (!_handlers.TryAdd(method, factory))
        {
            throw new InvalidOperationException($"{_id}: handler for '{method}' already registered");
        }
    }

    public IPaymentHandler CreateHandler(IPaymentMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (!_handlers.TryGetValue(method.Id, out var factory))
        {
            throw new NotSupportedException($"{_id} does not support payment method '{method.Id}'");
        }

        return factory(method);
    }

    /// <summary>결제수단의 채널을 핸들러가 기대하는 종류로 꺼낸다.</summary>
    protected static T ChannelAs<T>(IPaymentMethod method) where T : class, IPaymentChannel
    {
        ArgumentNullException.ThrowIfNull(method);
        return method.Channel as T ?? throw new InvalidOperationException(
            $"payment method '{method.Id}' requires {typeof(T).Name} but channel '{method.Channel.Name}' is {method.Channel.GetType().Name}");
    }
}
