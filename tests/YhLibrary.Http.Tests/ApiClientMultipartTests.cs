using System.Text;
using YhLibrary.Serialization;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientMultipartTests
{
    private record UploadResult(string Id);

    private static (ApiClient client, StubHttpMessageHandler handler) CreateSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = new ApiClient(httpClient, new JsonSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task PostMultipartAsync_SetsMultipartContentType()
    {
        var (client, handler) = CreateSut();
        var form = new MultipartFormBuilder().AddText("name", "Alice");

        await client.PostMultipartAsync("/upload", form);

        Assert.AreEqual(HttpMethod.Post, handler.LastRequest?.Method);
        StringAssert.StartsWith(handler.LastRequestContentType, "multipart/form-data");
    }

    [TestMethod]
    public async Task PostMultipartAsync_BodyContainsTextField()
    {
        var (client, handler) = CreateSut();
        var form = new MultipartFormBuilder().AddText("description", "My photo");

        await client.PostMultipartAsync("/upload", form);

        StringAssert.Contains(handler.LastRequestBody, "name=description");
        StringAssert.Contains(handler.LastRequestBody, "My photo");
    }

    [TestMethod]
    public async Task PostMultipartAsync_BodyContainsFileFieldAndContentType()
    {
        var (client, handler) = CreateSut();
        var form = new MultipartFormBuilder()
            .AddFile("avatar", "photo.jpg", Encoding.UTF8.GetBytes("FAKE_JPEG"), "image/jpeg");

        await client.PostMultipartAsync("/upload", form);

        StringAssert.Contains(handler.LastRequestBody, "name=avatar");
        StringAssert.Contains(handler.LastRequestBody, "filename=photo.jpg");
        StringAssert.Contains(handler.LastRequestBody, "image/jpeg");
        StringAssert.Contains(handler.LastRequestBody, "FAKE_JPEG");
    }

    [TestMethod]
    public async Task PostMultipartAsync_WithResponseType_DeserializesResponse()
    {
        var (client, handler) = CreateSut();
        handler.ResponseBody = """{"id":"upload-42"}""";
        var form = new MultipartFormBuilder()
            .AddText("name", "Alice")
            .AddFile("avatar", "photo.jpg", [1, 2, 3], "image/jpeg");

        var result = await client.PostMultipartAsync<UploadResult>("/upload", form);

        Assert.IsNotNull(result);
        Assert.AreEqual("upload-42", result.Id);
    }

    [TestMethod]
    public async Task PostMultipartAsync_AcceptsStreamFile()
    {
        var (client, handler) = CreateSut();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("STREAMED"));
        var form = new MultipartFormBuilder()
            .AddFile("data", "data.bin", stream, "application/octet-stream");

        await client.PostMultipartAsync("/upload", form);

        StringAssert.Contains(handler.LastRequestBody, "filename=data.bin");
        StringAssert.Contains(handler.LastRequestBody, "STREAMED");
    }
}
