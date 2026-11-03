using System.Net.Http.Headers;

namespace YhLibrary.Http;

public sealed class MultipartFormBuilder
{
    private readonly MultipartFormDataContent _content = new();

    public MultipartFormBuilder AddText(string name, string value)
    {
        _content.Add(new StringContent(value), name);
        return this;
    }

    public MultipartFormBuilder AddFile(string name, string fileName, byte[] data, string contentType)
    {
        var part = new ByteArrayContent(data);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        _content.Add(part, name, fileName);
        return this;
    }

    public MultipartFormBuilder AddFile(string name, string fileName, Stream stream, string contentType)
    {
        var part = new StreamContent(stream);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        _content.Add(part, name, fileName);
        return this;
    }

    internal MultipartFormDataContent Build() => _content;
}
