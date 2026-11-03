using System.Net.Http.Headers;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Internal;

internal sealed class BinarySerializerAdapter : IContentAdapter
{
    private readonly IBinarySerializer _serializer;

    public BinarySerializerAdapter(IBinarySerializer serializer)
    {
        _serializer = serializer;
    }

    public string ContentType => _serializer.ContentType;

    public HttpContent BuildContent<T>(T value)
    {
        var bytes = _serializer.Serialize(value);
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
        return content;
    }

    public T? Deserialize<T>(byte[] body)
    {
        if (body.Length == 0) return default;
        return _serializer.Deserialize<T>(body);
    }
}
