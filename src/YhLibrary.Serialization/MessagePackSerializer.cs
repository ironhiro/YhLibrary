using MessagePack;
using MessagePack.Resolvers;
using MsgPack = MessagePack.MessagePackSerializer;

namespace YhLibrary.Serialization;

public sealed class MessagePackSerializer : IBinarySerializer
{
    private readonly MessagePackSerializerOptions _options;

    public MessagePackSerializer()
        : this(CreateDefaultOptions())
    {
    }

    public MessagePackSerializer(MessagePackSerializerOptions options)
    {
        _options = options;
    }

    public string ContentType => "application/x-msgpack";

    public byte[] Serialize<T>(T value) => MsgPack.Serialize(value, _options);

    public T? Deserialize<T>(byte[] data) => MsgPack.Deserialize<T>(data, _options);

    public static MessagePackSerializerOptions CreateDefaultOptions() =>
        MessagePackSerializerOptions.Standard.WithResolver(ContractlessStandardResolver.Instance);
}
