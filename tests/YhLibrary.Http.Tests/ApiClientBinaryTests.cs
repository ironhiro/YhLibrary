using System.Text;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientBinaryTests
{
    private record UploadResult(string Id, int Size);

    private static (ApiClient client, StubHttpMessageHandler handler) CreateSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = new ApiClient(httpClient, new JsonSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task GetBytesAsync_ReturnsResponseBytes()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        handler.ResponseContentType = "image/png";

        var bytes = await client.GetBytesAsync("/files/logo.png");

        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes);
    }

    [TestMethod]
    public async Task GetBytesAsync_SetsAcceptToWildcard()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBytes = [];

        await client.GetBytesAsync("/files/logo.png");

        Assert.IsNotNull(handler.LastRequest);
        Assert.IsTrue(handler.LastRequest.Headers.Accept.Any(h => h.MediaType == "*/*"));
    }

    [TestMethod]
    public async Task GetStreamAsync_ReturnsReadableStream()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBytes = Encoding.UTF8.GetBytes("hello world");

        await using var stream = await client.GetStreamAsync("/files/data.bin");
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync();

        Assert.AreEqual("hello world", content);
    }

    [TestMethod]
    public async Task PostBytesAsync_SendsRawBytesWithGivenContentType()
    {
        var (client, handler) = CreateSut();
        var payload = new byte[] { 1, 2, 3, 4, 5 };

        await client.PostBytesAsync("/upload", payload, "application/octet-stream");

        Assert.AreEqual(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.AreEqual("application/octet-stream", handler.LastRequestContentType);
        CollectionAssert.AreEqual(payload, handler.LastRequestBytes);
    }

    [TestMethod]
    public async Task PostBytesAsync_WithResponseType_DeserializesResponse()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = """{"id":"abc123","size":42}""";
        var payload = new byte[] { 1, 2, 3 };

        var result = await client.PostBytesAsync<UploadResult>("/upload", payload, "image/png");

        Assert.IsNotNull(result);
        Assert.AreEqual("abc123", result.Id);
        Assert.AreEqual(42, result.Size);
        Assert.AreEqual("image/png", handler.LastRequestContentType);
    }

    [TestMethod]
    public async Task PutBytesAsync_SendsPutVerbWithBytes()
    {
        var (client, handler) = CreateSut();
        var payload = new byte[] { 9, 8, 7 };

        await client.PutBytesAsync("/files/abc", payload, "application/octet-stream");

        Assert.AreEqual(HttpMethod.Put, handler.LastRequest?.Method);
        CollectionAssert.AreEqual(payload, handler.LastRequestBytes);
    }

    [TestMethod]
    public async Task PutBytesAsync_WithResponseType_DeserializesResponse()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = """{"id":"xyz","size":3}""";

        var result = await client.PutBytesAsync<UploadResult>("/files/xyz", [9, 8, 7], "application/octet-stream");

        Assert.IsNotNull(result);
        Assert.AreEqual("xyz", result.Id);
    }
}
