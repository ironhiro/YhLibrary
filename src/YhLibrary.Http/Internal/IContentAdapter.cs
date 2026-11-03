namespace YhLibrary.Http.Internal;

internal interface IContentAdapter
{
    string ContentType { get; }

    HttpContent BuildContent<T>(T value);

    T? Deserialize<T>(byte[] body);
}
