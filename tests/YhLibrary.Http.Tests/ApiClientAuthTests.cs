using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientAuthTests
{
    private static (ApiClient client, StubHttpMessageHandler handler) CreateSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = new ApiClient(httpClient, new JsonSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task SetBearerToken_AddsAuthorizationHeader()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        client.SetBearerToken("abc.def.ghi");
        await client.GetAsync<object>("/me");

        Assert.AreEqual("Bearer", handler.LastRequest?.Headers.Authorization?.Scheme);
        Assert.AreEqual("abc.def.ghi", handler.LastRequest?.Headers.Authorization?.Parameter);
    }

    [TestMethod]
    public async Task SetApiKey_AddsCustomHeader()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        client.SetApiKey("X-Api-Key", "secret-key-1");
        await client.GetAsync<object>("/data");

        Assert.IsTrue(handler.LastRequest!.Headers.TryGetValues("X-Api-Key", out var values));
        Assert.AreEqual("secret-key-1", values!.Single());
    }

    [TestMethod]
    public async Task SetApiKey_ReplacesExistingValue()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        client.SetApiKey("X-Api-Key", "old");
        client.SetApiKey("X-Api-Key", "new");
        await client.GetAsync<object>("/data");

        Assert.IsTrue(handler.LastRequest!.Headers.TryGetValues("X-Api-Key", out var values));
        Assert.AreEqual("new", values!.Single());
    }

    [TestMethod]
    public async Task ClearAuthorization_RemovesBearerHeader()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = "{}";

        client.SetBearerToken("abc");
        client.ClearAuthorization();
        await client.GetAsync<object>("/me");

        Assert.IsNull(handler.LastRequest?.Headers.Authorization);
    }
}
