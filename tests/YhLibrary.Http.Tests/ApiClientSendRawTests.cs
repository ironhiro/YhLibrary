using System.Net;
using System.Net.Http.Headers;
using System.Text;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientSendRawTests
{
    private static (ApiClient client, StubHttpMessageHandler handler) CreateSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = new ApiClient(httpClient, new JsonSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task SendRawAsync_ReturnsNonSuccessStatus_WithoutThrowing()
    {
        var (client, handler) = CreateSut();
        handler.StatusCode = HttpStatusCode.NotFound;
        handler.ResponseBody = """{"error":"missing"}""";

        using var request = new HttpRequestMessage(HttpMethod.Get, "/things/1");
        using var response = await client.SendRawAsync(request);

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.AreEqual("""{"error":"missing"}""", body);
    }

    [TestMethod]
    public async Task SendRawAsync_PreservesCustomRequestHeaders()
    {
        var (client, handler) = CreateSut();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/echo");
        request.Headers.Add("X-Trace-Id", "trace-123");
        request.Headers.UserAgent.ParseAdd("YhLibrary-WpfDemo/1.0");
        using var response = await client.SendRawAsync(request);

        Assert.AreEqual("trace-123", handler.LastRequest?.Headers.GetValues("X-Trace-Id").Single());
        Assert.AreEqual("YhLibrary-WpfDemo/1.0", handler.LastRequest?.Headers.UserAgent.ToString());
    }

    [TestMethod]
    public async Task SendRawAsync_SendsArbitraryContentType()
    {
        var (client, handler) = CreateSut();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/things")
        {
            Content = new StringContent("name=alice&age=30", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        using var response = await client.SendRawAsync(request);

        Assert.AreEqual("application/x-www-form-urlencoded", handler.LastRequestContentType);
        Assert.AreEqual("name=alice&age=30", handler.LastRequestBody);
    }

    [TestMethod]
    public async Task SendRawAsync_ResponseHeadersReadable()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        using var request = new HttpRequestMessage(HttpMethod.Get, "/me");
        using var response = await client.SendRawAsync(request);

        Assert.IsNotNull(response.Content.Headers.ContentType);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
    }

    [TestMethod]
    public async Task SendRawAsync_RespectsCancellation()
    {
        var (client, _) = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/me");
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => client.SendRawAsync(request, cts.Token));
    }

    [TestMethod]
    public async Task SendRawAsync_HonorsBearerTokenSetOnClient()
    {
        var (client, handler) = CreateSut();
        client.SetBearerToken("token-xyz");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/me");
        using var response = await client.SendRawAsync(request);

        Assert.AreEqual("Bearer", handler.LastRequest?.Headers.Authorization?.Scheme);
        Assert.AreEqual("token-xyz", handler.LastRequest?.Headers.Authorization?.Parameter);
    }
}
