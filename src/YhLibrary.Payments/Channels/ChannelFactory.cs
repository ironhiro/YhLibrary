using YhLibrary.Framing;
using YhLibrary.Payments.Configuration;

namespace YhLibrary.Payments.Channels;

public interface IChannelFactory
{
    /// <param name="codec">이 채널에 바인딩된 오프라인 결제사의 코덱. HTTP 채널이면 null.</param>
    IPaymentChannel Create(ChannelOptions options, IFrameCodec? codec);
}

/// <summary>
/// 기본 채널 팩토리. 새 채널 종류(MDB, USB HID …)는 <see cref="Register{TOptions}"/>로 추가한다.
/// </summary>
public sealed class ChannelFactory : IChannelFactory
{
    private readonly Dictionary<Type, Func<ChannelOptions, IFrameCodec?, IPaymentChannel>> _creators = [];

    public ChannelFactory()
    {
        Register<SerialChannelOptions>((o, codec) => new SerialFramedChannel(o.Name, o.Port, RequireCodec(o, codec)));
        Register<TcpChannelOptions>((o, codec) => new TcpFramedChannel(o.Name, o.Host, o.Port, RequireCodec(o, codec), o.ConnectTimeout));
        Register<HttpChannelOptions>((o, _) => new HttpPaymentChannel(o.Name, o.BaseAddress, o.Timeout));
    }

    public ChannelFactory Register<TOptions>(Func<TOptions, IFrameCodec?, IPaymentChannel> creator) where TOptions : ChannelOptions
    {
        ArgumentNullException.ThrowIfNull(creator);
        _creators[typeof(TOptions)] = (o, codec) => creator((TOptions)o, codec);
        return this;
    }

    public IPaymentChannel Create(ChannelOptions options, IFrameCodec? codec)
    {
        ArgumentNullException.ThrowIfNull(options);
        return _creators.TryGetValue(options.GetType(), out var creator)
            ? creator(options, codec)
            : throw new NotSupportedException($"no channel creator registered for {options.GetType().Name}");
    }

    private static IFrameCodec RequireCodec(ChannelOptions options, IFrameCodec? codec) =>
        codec ?? throw new InvalidOperationException(
            $"channel '{options.Name}' is a framed channel but no offline provider (frame codec) is bound to it");
}
