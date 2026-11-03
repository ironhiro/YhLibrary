using System.Net;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientTests
{
    private record Person(string Name, int Age);

    private static (ApiClient client, StubHttpMessageHandler handler) CreateSut(ISerializer? serializer = null)
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = new ApiClient(httpClient, serializer ?? new JsonSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task GetAsync_DeserializesJsonResponse()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = """{"name":"Alice","age":30}""";

        var result = await client.GetAsync<Person>("/people/1");

        Assert.IsNotNull(result);
        Assert.AreEqual("Alice", result.Name);
        Assert.AreEqual(30, result.Age);
    }

    [TestMethod]
    public async Task GetAsync_SetsAcceptHeaderFromSerializer()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        await client.GetAsync<Person>("/people/1");

        Assert.IsNotNull(handler.LastRequest);
        Assert.AreEqual(HttpMethod.Get, handler.LastRequest.Method);
        Assert.IsTrue(handler.LastRequest.Headers.Accept.Any(h => h.MediaType == "application/json"));
    }

    [TestMethod]
    public async Task GetAsync_UsesXmlAcceptWhenXmlSerializer()
    {
        var (client, handler) = CreateSut(new XmlSerializer());
        handler.ResponseBody = """<?xml version="1.0" encoding="utf-8"?><XmlPerson><Name>Bob</Name><Age>25</Age></XmlPerson>""";
        handler.ResponseContentType = "application/xml";

        await client.GetAsync<XmlPerson>("/people/1");

        Assert.IsNotNull(handler.LastRequest);
        Assert.IsTrue(handler.LastRequest.Headers.Accept.Any(h => h.MediaType == "application/xml"));
    }

    [TestMethod]
    public async Task PostAsync_SerializesBodyAndReturnsResponse()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = """{"name":"Alice","age":31}""";

        var result = await client.PostAsync<Person, Person>("/people", new Person("Alice", 30));

        Assert.IsNotNull(result);
        Assert.AreEqual(31, result.Age);
        Assert.AreEqual("""{"name":"Alice","age":30}""", handler.LastRequestBody);
    }

    [TestMethod]
    public async Task PostAsync_SetsContentTypeFromSerializer()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        await client.PostAsync<Person, Person>("/people", new Person("Alice", 30));

        Assert.IsNotNull(handler.LastRequest?.Content);
        Assert.AreEqual("application/json", handler.LastRequest.Content.Headers.ContentType?.MediaType);
    }

    [TestMethod]
    public async Task PostAsync_WithoutResponseType_StillSendsBody()
    {
        var (client, handler) = CreateSut();

        await client.PostAsync("/people", new Person("Alice", 30));

        Assert.AreEqual("""{"name":"Alice","age":30}""", handler.LastRequestBody);
    }

    [TestMethod]
    public async Task PutAsync_SendsPutVerb()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        await client.PutAsync<Person, Person>("/people/1", new Person("Alice", 30));

        Assert.AreEqual(HttpMethod.Put, handler.LastRequest?.Method);
    }

    [TestMethod]
    public async Task DeleteAsync_SendsDeleteVerb()
    {
        var (client, handler) = CreateSut();

        await client.DeleteAsync("/people/1");

        Assert.AreEqual(HttpMethod.Delete, handler.LastRequest?.Method);
    }

    [TestMethod]
    public async Task SendAsync_ThrowsOnNonSuccessStatus()
    {
        var (client, handler) = CreateSut();
        handler.StatusCode = HttpStatusCode.InternalServerError;
        handler.ResponseBody = """{"error":"boom"}""";

        await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => client.GetAsync<Person>("/people/1"));
    }

    [TestMethod]
    public async Task GetAsync_ReturnsDefaultForEmptyResponseBody()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = string.Empty;

        var result = await client.GetAsync<Person>("/people/1");

        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task SendAsync_PropagatesCancellation()
    {
        var (client, _) = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => client.GetAsync<Person>("/people/1", cts.Token));
    }

    public class XmlPerson
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }
}
