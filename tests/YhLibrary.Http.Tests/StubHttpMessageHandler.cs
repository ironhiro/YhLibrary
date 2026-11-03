using System.Net;
using System.Net.Http.Headers;

namespace YhLibrary.Http.Tests;

internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastRequestBody { get; private set; }
    public byte[]? LastRequestBytes { get; private set; }
    public string? LastRequestContentType { get; private set; }
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
    public string ResponseBody { get; set; } = string.Empty;
    public byte[]? ResponseBytes { get; set; }
    public string ResponseContentType { get; set; } = "application/json";

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        LastRequest = request;
        if (request.Content is not null)
        {
            LastRequestContentType = request.Content.Headers.ContentType?.MediaType;
            LastRequestBytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            LastRequestBody = System.Text.Encoding.UTF8.GetString(LastRequestBytes);
        }

        HttpContent responseContent = ResponseBytes is not null
            ? new ByteArrayContent(ResponseBytes)
            : new StringContent(ResponseBody, System.Text.Encoding.UTF8, ResponseContentType);

        if (ResponseBytes is not null)
        {
            responseContent.Headers.ContentType = new MediaTypeHeaderValue(ResponseContentType);
        }

        return new HttpResponseMessage(StatusCode)
        {
            Content = responseContent,
        };
    }
}
