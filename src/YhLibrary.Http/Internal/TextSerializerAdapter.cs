using System.Text;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Internal;

internal sealed class TextSerializerAdapter : IContentAdapter
{
    private readonly ISerializer _serializer;

    public TextSerializerAdapter(ISerializer serializer)
    {
        _serializer = serializer;
    }

    public string ContentType => _serializer.ContentType;

    public HttpContent BuildContent<T>(T value)
    {
        var serialized = _serializer.Serialize(value);
        return new StringContent(serialized, Encoding.UTF8, ContentType);
    }

    public T? Deserialize<T>(byte[] body)
    {
        if (body.Length == 0) return default;
        var text = Encoding.UTF8.GetString(body);
        return _serializer.Deserialize<T>(text);
    }
}
