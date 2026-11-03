using System.Net.Http.Headers;
using YhLibrary.Http.Internal;
using YhLibrary.Serialization;
using YhLibrary.Shared;

namespace YhLibrary.Http;

public sealed class ApiClient
{
    private readonly HttpClient _httpClient;
    private readonly IContentAdapter _adapter;

    /// <summary>
    /// 텍스트 직렬화기(JSON / XML / YAML 등)와 함께 ApiClient 생성. 일반적인 경로.
    /// `IHttpClientFactory.AddHttpClient&lt;ApiClient&gt;` typed factory 와도 호환.
    /// </summary>
    public ApiClient(HttpClient httpClient, ISerializer serializer)
        : this(httpClient, new TextSerializerAdapter(serializer))
    {
    }

    private ApiClient(HttpClient httpClient, IContentAdapter adapter)
    {
        _httpClient = httpClient;
        _adapter = adapter;
    }

    /// <summary>
    /// 바이너리 직렬화기(Protobuf / MessagePack)로 <see cref="ApiClient"/> 생성.
    /// 별도 static factory 인 이유: 같은 <c>(HttpClient, X)</c> 시그니처 생성자가 둘이면
    /// `AddHttpClient&lt;ApiClient&gt;` typed factory 가 ambiguous 로 throw 함.
    /// 한 쪽을 factory 로 분리해 유일한 public ctor 만 남김.
    /// </summary>
    public static ApiClient ForBinary(HttpClient httpClient, IBinarySerializer serializer)
        => new(httpClient, new BinarySerializerAdapter(serializer));

    public void SetBearerToken(string token)
    {
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(AuthScheme.Bearer, token);
    }

    public void SetApiKey(string headerName, string value)
    {
        _httpClient.DefaultRequestHeaders.Remove(headerName);
        _httpClient.DefaultRequestHeaders.Add(headerName, value);
    }

    public void ClearAuthorization()
    {
        _httpClient.DefaultRequestHeaders.Authorization = null;
    }

    public Task<TResponse?> GetAsync<TResponse>(string url, CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Get, url, content: null, cancellationToken);

    public Task<TResponse?> PostAsync<TRequest, TResponse>(string url, TRequest body, CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Post, url, _adapter.BuildContent(body), cancellationToken);

    public Task PostAsync<TRequest>(string url, TRequest body, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, url, _adapter.BuildContent(body), cancellationToken);

    public Task<TResponse?> PutAsync<TRequest, TResponse>(string url, TRequest body, CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Put, url, _adapter.BuildContent(body), cancellationToken);

    public Task PutAsync<TRequest>(string url, TRequest body, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, url, _adapter.BuildContent(body), cancellationToken);

    public Task DeleteAsync(string url, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, url, content: null, cancellationToken);

    public async Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        using var response = await SendRawAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <summary>
    /// Sends an arbitrary <see cref="HttpRequestMessage"/> using the configured <see cref="HttpClient"/>
    /// and returns the raw <see cref="HttpResponseMessage"/>. Does NOT throw on non-success status codes —
    /// the caller is responsible for inspecting the status, headers, and disposing the response.
    /// </summary>
    public Task<HttpResponseMessage> SendRawAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default)
    {
        return _httpClient.SendAsync(request, cancellationToken);
    }

    public async Task<Stream> GetStreamAsync(string url, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStreamAsync(cancellationToken);
    }

    public Task PostBytesAsync(string url, byte[] data, string contentType, CancellationToken cancellationToken = default) =>
        SendBinaryAsync(HttpMethod.Post, url, data, contentType, cancellationToken);

    public Task<TResponse?> PostBytesAsync<TResponse>(string url, byte[] data, string contentType, CancellationToken cancellationToken = default) =>
        SendBinaryAsync<TResponse>(HttpMethod.Post, url, data, contentType, cancellationToken);

    public Task PutBytesAsync(string url, byte[] data, string contentType, CancellationToken cancellationToken = default) =>
        SendBinaryAsync(HttpMethod.Put, url, data, contentType, cancellationToken);

    public Task<TResponse?> PutBytesAsync<TResponse>(string url, byte[] data, string contentType, CancellationToken cancellationToken = default) =>
        SendBinaryAsync<TResponse>(HttpMethod.Put, url, data, contentType, cancellationToken);

    public async Task PostMultipartAsync(string url, MultipartFormBuilder form, CancellationToken cancellationToken = default)
    {
        using var content = form.Build();
        using var response = await SendCoreAsync(HttpMethod.Post, url, content, cancellationToken);
    }

    public Task<TResponse?> PostMultipartAsync<TResponse>(string url, MultipartFormBuilder form, CancellationToken cancellationToken = default) =>
        SendAsync<TResponse>(HttpMethod.Post, url, form.Build(), cancellationToken);

    private async Task<TResponse?> SendAsync<TResponse>(
        HttpMethod method,
        string url,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        using var response = await SendCoreAsync(method, url, content, cancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return _adapter.Deserialize<TResponse>(body);
    }

    private async Task SendAsync(
        HttpMethod method,
        string url,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        using var response = await SendCoreAsync(method, url, content, cancellationToken);
    }

    private async Task SendBinaryAsync(
        HttpMethod method,
        string url,
        byte[] data,
        string contentType,
        CancellationToken cancellationToken)
    {
        using var content = BuildRawBinaryContent(data, contentType);
        using var response = await SendCoreAsync(method, url, content, cancellationToken);
    }

    private async Task<TResponse?> SendBinaryAsync<TResponse>(
        HttpMethod method,
        string url,
        byte[] data,
        string contentType,
        CancellationToken cancellationToken)
    {
        using var content = BuildRawBinaryContent(data, contentType);
        return await SendAsync<TResponse>(method, url, content, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method,
        string url,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(_adapter.ContentType));
        if (content is not null)
        {
            request.Content = content;
        }
        var response = await SendRawAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return response;
    }

    private static HttpContent BuildRawBinaryContent(byte[] data, string contentType)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }
}
