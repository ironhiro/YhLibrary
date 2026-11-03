using System.Net;
using System.Net.Http.Headers;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class RetryOptionsDefaultTests
{
    [TestMethod]
    public void Defaults_MatchRetryDefaults()
    {
        var options = new RetryOptions();

        Assert.AreEqual(3, options.MaxAttempts);
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), options.BaseDelay);
        Assert.IsFalse(options.RetryNonIdempotent);
    }
}

[TestClass]
public sealed class RetryHandlerVerbAndStatusTests
{
    private static readonly RetryOptions FastRetry = new()
    {
        MaxAttempts = 3,
        BaseDelay = TimeSpan.Zero,
    };

    private static (HttpClient client, CountingHandler counter) CreateClient(RetryOptions options)
    {
        var counter = new CountingHandler();
        var retry = new RetryHandler(options, counter);
        var client = new HttpClient(retry) { BaseAddress = new Uri("https://example.com") };
        return (client, counter);
    }

    [TestMethod]
    public async Task RetriesOn408()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.RequestTimeout);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.GetAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOn502()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.BadGateway);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.GetAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOn504()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.GatewayTimeout);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.GetAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesDeleteByDefault()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.FinalStatus = HttpStatusCode.OK;

        await client.DeleteAsync("/data");

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesHeadByDefault()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.FinalStatus = HttpStatusCode.OK;

        using var req = new HttpRequestMessage(HttpMethod.Head, "/data");
        await client.SendAsync(req);

        Assert.AreEqual(2, counter.CallCount);
    }

    [TestMethod]
    public async Task RetriesOptionsByDefault()
    {
        var (client, counter) = CreateClient(FastRetry);
        counter.StatusSequence.Enqueue(HttpStatusCode.ServiceUnavailable);
        counter.FinalStatus = HttpStatusCode.OK;

        using var req = new HttpRequestMessage(HttpMethod.Options, "/data");
        await client.SendAsync(req);

        Assert.AreEqual(2, counter.CallCount);
    }
}

[TestClass]
public sealed class ApiClientStreamGapTests
{
    private static (ApiClient client, StubHttpMessageHandler stub) CreateClient()
    {
        var stub = new StubHttpMessageHandler();
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://example.com") };
        var api = new ApiClient(http, new JsonSerializer());
        return (api, stub);
    }

    [TestMethod]
    public async Task GetStreamAsync_UsesGetMethod()
    {
        var (api, stub) = CreateClient();
        stub.ResponseBytes = [0x01, 0x02];

        using var stream = await api.GetStreamAsync("/data");

        Assert.AreEqual(HttpMethod.Get, stub.LastRequest!.Method);
    }

    [TestMethod]
    public async Task GetStreamAsync_SendsWildcardAccept()
    {
        var (api, stub) = CreateClient();
        stub.ResponseBytes = [0x01, 0x02];

        using var stream = await api.GetStreamAsync("/data");

        Assert.IsTrue(stub.LastRequest!.Headers.Accept.Any(h => h.MediaType == "*/*"));
    }

    [TestMethod]
    public async Task GetStreamAsync_NonSuccess_Throws()
    {
        var (api, stub) = CreateClient();
        stub.StatusCode = HttpStatusCode.InternalServerError;

        await Assert.ThrowsAsync<HttpRequestException>(() => api.GetStreamAsync("/data"));
    }

    [TestMethod]
    public async Task GetBytesAsync_NonSuccess_Throws()
    {
        var (api, stub) = CreateClient();
        stub.StatusCode = HttpStatusCode.InternalServerError;

        await Assert.ThrowsAsync<HttpRequestException>(() => api.GetBytesAsync("/data"));
    }
}

[TestClass]
public sealed class MultipartFormBuilderUnitTests
{
    [TestMethod]
    public void AddText_ReturnsSelfForChaining()
    {
        var builder = new MultipartFormBuilder();
        var same = builder.AddText("name", "value");
        Assert.AreSame(builder, same);
    }

    [TestMethod]
    public void AddFileBytes_ReturnsSelfForChaining()
    {
        var builder = new MultipartFormBuilder();
        var same = builder.AddFile("file", "x.bin", [0x01], "application/octet-stream");
        Assert.AreSame(builder, same);
    }

    [TestMethod]
    public void AddFileStream_ReturnsSelfForChaining()
    {
        var builder = new MultipartFormBuilder();
        using var ms = new MemoryStream([0x01]);
        var same = builder.AddFile("file", "x.bin", ms, "application/octet-stream");
        Assert.AreSame(builder, same);
    }

    [TestMethod]
    public async Task AddText_RendersAsFormDataPart()
    {
        var builder = new MultipartFormBuilder()
            .AddText("name", "Alice")
            .AddText("city", "Seoul");

        var rendered = await RenderAsync(builder);

        StringAssert.Contains(rendered, "form-data");
        StringAssert.Contains(rendered, "name");
        StringAssert.Contains(rendered, "Alice");
        StringAssert.Contains(rendered, "city");
        StringAssert.Contains(rendered, "Seoul");
    }

    [TestMethod]
    public async Task AddFileBytes_RendersWithFileNameAndContentType()
    {
        var builder = new MultipartFormBuilder()
            .AddFile("upload", "doc.txt", "hello"u8.ToArray(), "text/plain");

        var rendered = await RenderAsync(builder);

        StringAssert.Contains(rendered, "doc.txt");
        StringAssert.Contains(rendered, "text/plain");
        StringAssert.Contains(rendered, "hello");
    }

    private static async Task<string> RenderAsync(MultipartFormBuilder builder)
    {
        var stub = new StubHttpMessageHandler();
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://example.com") };
        var api = new ApiClient(http, new JsonSerializer());

        await api.PostMultipartAsync("/upload", builder);
        return stub.LastRequestBody ?? string.Empty;
    }
}
