using System.Diagnostics.CodeAnalysis;
using YhLibrary.Framing;
using YhLibrary.Payments.Channels;
using YhLibrary.Payments.Configuration;

namespace YhLibrary.Payments;

internal sealed record BoundPaymentMethod(PaymentMethodId Id, PaymentMode Mode, IPaymentChannel Channel) : IPaymentMethod;

/// <summary>빌드된 결제 구성. 채널의 수명을 소유한다.</summary>
public sealed class PaymentRegistry : IPaymentRegistry
{
    private readonly IReadOnlyList<IPaymentChannel> _channels;
    private bool _disposed;

    internal PaymentRegistry(
        IReadOnlyList<ProviderDescriptor> providers,
        IReadOnlyList<IPaymentProcessor> processors,
        IReadOnlyList<IPaymentChannel> channels)
    {
        Providers = providers;
        Processors = processors;
        _channels = channels;
    }

    public IReadOnlyList<ProviderDescriptor> Providers { get; }

    public IReadOnlyList<IPaymentProcessor> Processors { get; }

    public IReadOnlyList<IPaymentChannel> Channels => _channels;

    public IEnumerable<ProviderDescriptor> FindProviders(RegionCode region, PaymentMethodId? method = null, PaymentMode? mode = null) =>
        Providers.Where(p => p.Supports(region)
                             && (method is null || p.Supports(method.Value))
                             && (mode is null || p.Mode == mode));

    public IPaymentProcessor Resolve(PaymentMethodId method, string? providerId = null)
    {
        var candidates = Match(method, providerId);
        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new KeyNotFoundException(providerId is null
                ? $"no processor bound for payment method '{method}'"
                : $"no processor bound for payment method '{method}' with provider '{providerId}'"),
            _ => throw new InvalidOperationException(
                $"payment method '{method}' is bound to several providers ({string.Join(", ", candidates.Select(c => c.Provider.Id))}); pass providerId"),
        };
    }

    public bool TryResolve(PaymentMethodId method, string? providerId, [NotNullWhen(true)] out IPaymentProcessor? processor)
    {
        var candidates = Match(method, providerId);
        processor = candidates.Count == 1 ? candidates[0] : null;
        return processor is not null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        // 한 채널의 Dispose가 실패해도 나머지(잠긴 시리얼 포트 등)는 반드시 정리한다.
        List<Exception>? errors = null;
        foreach (var channel in _channels)
        {
            try
            {
                await channel.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                (errors ??= []).Add(ex);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException("one or more payment channels failed to dispose", errors);
        }
    }

    private List<IPaymentProcessor> Match(PaymentMethodId method, string? providerId) =>
        [.. Processors.Where(p => p.Method.Id == method
                                  && (providerId is null || string.Equals(p.Provider.Id, providerId, StringComparison.OrdinalIgnoreCase)))];
}

/// <summary>
/// 결제 구성 빌더. 결제사 등록 → 채널 정의 → 결제수단 바인딩 → <see cref="Build"/>.
/// 잘못된 구성(없는 결제사·채널, 미지원 수단·국가, 한 단말 포트를 여러 결제사가 공유)은 빌드 시점에 예외로 드러난다.
/// </summary>
public sealed class PaymentRegistryBuilder
{
    private readonly Dictionary<string, IPaymentProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<IFrameCodec?, IPaymentChannel>> _channels = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PaymentMethodBinding> _bindings = [];
    private IChannelFactory _channelFactory = new ChannelFactory();
    private PaymentProcessorOptions _processorOptions = new();
    private RegionCode? _region;

    public PaymentRegistryBuilder AddProvider(IPaymentProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.TryAdd(provider.Descriptor.Id, provider))
        {
            throw new InvalidOperationException($"provider '{provider.Descriptor.Id}' is already registered");
        }

        return this;
    }

    public PaymentRegistryBuilder UseChannelFactory(IChannelFactory factory)
    {
        _channelFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        return this;
    }

    public PaymentRegistryBuilder AddChannel(ChannelOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AddChannel(options.Name, codec => _channelFactory.Create(options, codec));
    }

    /// <summary>직접 만든 채널 등록. <paramref name="factory"/>는 바인딩된 결제사의 코덱을 받는다.</summary>
    public PaymentRegistryBuilder AddChannel(string name, Func<IFrameCodec?, IPaymentChannel> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(factory);
        if (!_channels.TryAdd(name, factory))
        {
            throw new InvalidOperationException($"channel '{name}' is already defined");
        }

        return this;
    }

    public PaymentRegistryBuilder Bind(PaymentMethodId method, string providerId, string channelName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelName);
        _bindings.Add(new PaymentMethodBinding { Method = method.Value, Provider = providerId, Channel = channelName });
        return this;
    }

    public PaymentRegistryBuilder ForRegion(RegionCode region)
    {
        _region = region;
        return this;
    }

    public PaymentRegistryBuilder WithProcessorOptions(PaymentProcessorOptions options)
    {
        _processorOptions = options ?? throw new ArgumentNullException(nameof(options));
        return this;
    }

    /// <summary>설정 파일(JSON)의 채널·바인딩·국가를 적용한다. 결제사는 코드로 <see cref="AddProvider"/> 해야 한다.</summary>
    public PaymentRegistryBuilder Configure(PaymentsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Region is not null) ForRegion(new RegionCode(options.Region));
        WithProcessorOptions(options.Processor);
        foreach (var channel in options.Channels) AddChannel(channel);
        foreach (var binding in options.Methods) Bind(new PaymentMethodId(binding.Method), binding.Provider, binding.Channel);
        return this;
    }

    public PaymentRegistry Build()
    {
        var plans = _bindings.Select(Validate).ToList();
        var created = new Dictionary<string, IPaymentChannel>(StringComparer.OrdinalIgnoreCase);
        var processors = new List<IPaymentProcessor>();

        try
        {
            foreach (var channelGroup in plans.GroupBy(p => p.ChannelName, StringComparer.OrdinalIgnoreCase))
            {
                var codec = ResolveSharedCodec(channelGroup.Key, channelGroup);
                created[channelGroup.Key] = _channels[channelGroup.Key](codec);
            }

            foreach (var plan in plans)
            {
                var method = new BoundPaymentMethod(plan.Method, plan.Provider.Descriptor.Mode, created[plan.ChannelName]);
                processors.Add(new PaymentProcessor(plan.Provider, method, _processorOptions));
            }
        }
        catch (Exception buildError)
        {
            // 여기까지 만든 채널은 한 번도 열리지 않았다. 정리 실패가 원래 빌드 예외를 가리지 않게 하고,
            // 나머지 채널도 계속 정리한다. 동기 IDisposable이 있으면 그쪽을 써서 UI 스레드에서의 sync-over-async를 피한다.
            List<Exception>? disposeErrors = null;
            foreach (var channel in created.Values)
            {
                try
                {
                    if (channel is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                    else
                    {
                        // 열리지 않은 채널의 DisposeAsync는 동기 완료돼야 한다 (IPaymentChannel 구현 규칙).
                        channel.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    }
                }
                catch (Exception ex)
                {
                    (disposeErrors ??= []).Add(ex);
                }
            }

            if (disposeErrors is not null)
            {
                buildError.Data["YhLibrary.Payments.ChannelDisposeErrors"] = disposeErrors;
            }

            throw;
        }

        return new PaymentRegistry(
            [.. _providers.Values.Select(p => p.Descriptor)],
            processors,
            [.. created.Values]);
    }

    private BindingPlan Validate(PaymentMethodBinding binding)
    {
        var method = new PaymentMethodId(binding.Method);
        if (!_providers.TryGetValue(binding.Provider, out var provider))
        {
            throw new InvalidOperationException($"binding '{method}': provider '{binding.Provider}' is not registered");
        }

        if (!_channels.ContainsKey(binding.Channel))
        {
            throw new InvalidOperationException($"binding '{method}': channel '{binding.Channel}' is not defined");
        }

        var descriptor = provider.Descriptor;
        if (!descriptor.Supports(method))
        {
            throw new InvalidOperationException($"binding '{method}': provider '{descriptor.Id}' does not support it");
        }

        if (_region is { } region && !descriptor.Supports(region))
        {
            throw new InvalidOperationException($"binding '{method}': provider '{descriptor.Id}' does not operate in {region}");
        }

        if (_bindings.Count(b => new PaymentMethodId(b.Method) == method
                                 && string.Equals(b.Provider, binding.Provider, StringComparison.OrdinalIgnoreCase)) > 1)
        {
            throw new InvalidOperationException($"binding '{method}' → '{descriptor.Id}' is declared more than once");
        }

        return new BindingPlan(method, provider, binding.Channel);
    }

    /// <summary>
    /// 프레임 채널은 한 결제사의 코덱으로만 해석할 수 있으므로, 같은 채널에 묶인 오프라인 결제사는 하나여야 한다.
    /// </summary>
    private static IFrameCodec? ResolveSharedCodec(string channelName, IEnumerable<BindingPlan> plans)
    {
        var offline = plans.Select(p => p.Provider).Where(p => p.FrameCodec is not null).Distinct().ToList();
        return offline.Count switch
        {
            0 => null,
            1 => offline[0].FrameCodec,
            _ => throw new InvalidOperationException(
                $"channel '{channelName}' is shared by several offline providers ({string.Join(", ", offline.Select(p => p.Descriptor.Id))}); a framed channel speaks one protocol"),
        };
    }

    private sealed record BindingPlan(PaymentMethodId Method, IPaymentProvider Provider, string ChannelName);
}
