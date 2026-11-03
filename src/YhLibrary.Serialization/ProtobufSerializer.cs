using ProtoBufNet = ProtoBuf.Serializer;

namespace YhLibrary.Serialization;

public sealed class ProtobufSerializer : IBinarySerializer
{
    public string ContentType => "application/x-protobuf";

    public byte[] Serialize<T>(T value)
    {
        using var stream = new MemoryStream();
        ProtoBufNet.Serialize(stream, value);
        return stream.ToArray();
    }

    public T? Deserialize<T>(byte[] data)
    {
        using var stream = new MemoryStream(data);
        return ProtoBufNet.Deserialize<T>(stream);
    }
}
