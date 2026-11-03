using MessagePack;
using ProtoBuf;
using YhLibrary.Serialization;
using MessagePackSerializer = YhLibrary.Serialization.MessagePackSerializer;

namespace YhLibrary.Http.Tests;

[TestClass]
public sealed class ApiClientBinarySerializerTests
{
    [ProtoContract]
    public class Person
    {
        [ProtoMember(1)] public string Name { get; set; } = string.Empty;
        [ProtoMember(2)] public int Age { get; set; }
    }

    public class MsgPackPerson
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }

    private static (ApiClient client, StubHttpMessageHandler handler) CreateProtobufSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = ApiClient.ForBinary(httpClient, new ProtobufSerializer());
        return (client, handler);
    }

    private static (ApiClient client, StubHttpMessageHandler handler) CreateMessagePackSut()
    {
        var handler = new StubHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.com") };
        var client = ApiClient.ForBinary(httpClient, new MessagePackSerializer());
        return (client, handler);
    }

    [TestMethod]
    public async Task Protobuf_PostAsync_SendsBytesAndDeserializesResponse()
    {
        var (client, handler) = CreateProtobufSut();
        var serializer = new ProtobufSerializer();
        handler.ResponseBytes = serializer.Serialize(new Person { Name = "Server", Age = 99 });
        handler.ResponseContentType = "application/x-protobuf";

        var result = await client.PostAsync<Person, Person>("/people", new Person { Name = "Alice", Age = 30 });

        Assert.IsNotNull(result);
        Assert.AreEqual("Server", result.Name);
        Assert.AreEqual(99, result.Age);

        var sentPerson = serializer.Deserialize<Person>(handler.LastRequestBytes!);
        Assert.AreEqual("Alice", sentPerson?.Name);
        Assert.AreEqual(30, sentPerson?.Age);
    }

    [TestMethod]
    public async Task Protobuf_SetsAcceptAndContentTypeHeaders()
    {
        var (client, handler) = CreateProtobufSut();
        handler.ResponseBytes = new ProtobufSerializer().Serialize(new Person { Name = "X", Age = 1 });
        handler.ResponseContentType = "application/x-protobuf";

        await client.PostAsync<Person, Person>("/people", new Person { Name = "Alice", Age = 30 });

        Assert.IsTrue(handler.LastRequest!.Headers.Accept.Any(h => h.MediaType == "application/x-protobuf"));
        Assert.AreEqual("application/x-protobuf", handler.LastRequestContentType);
    }

    [TestMethod]
    public async Task MessagePack_RoundTripsThroughApiClient()
    {
        var (client, handler) = CreateMessagePackSut();
        var serializer = new MessagePackSerializer();
        handler.ResponseBytes = serializer.Serialize(new MsgPackPerson { Name = "Server", Age = 99 });
        handler.ResponseContentType = "application/x-msgpack";

        var result = await client.PostAsync<MsgPackPerson, MsgPackPerson>("/people", new MsgPackPerson { Name = "Alice", Age = 30 });

        Assert.IsNotNull(result);
        Assert.AreEqual("Server", result.Name);
        Assert.AreEqual(99, result.Age);

        var sentPerson = serializer.Deserialize<MsgPackPerson>(handler.LastRequestBytes!);
        Assert.AreEqual("Alice", sentPerson?.Name);
        Assert.AreEqual(30, sentPerson?.Age);
    }

    [TestMethod]
    public async Task MessagePack_SetsCorrectContentType()
    {
        var (client, handler) = CreateMessagePackSut();
        handler.ResponseBytes = new MessagePackSerializer().Serialize(new MsgPackPerson { Name = "X", Age = 1 });
        handler.ResponseContentType = "application/x-msgpack";

        await client.PostAsync<MsgPackPerson, MsgPackPerson>("/people", new MsgPackPerson { Name = "Alice", Age = 30 });

        Assert.AreEqual("application/x-msgpack", handler.LastRequestContentType);
        Assert.IsTrue(handler.LastRequest!.Headers.Accept.Any(h => h.MediaType == "application/x-msgpack"));
    }

    [TestMethod]
    public async Task BinarySerializer_GetAsync_DeserializesBinaryResponse()
    {
        var (client, handler) = CreateProtobufSut();
        var serializer = new ProtobufSerializer();
        handler.ResponseBytes = serializer.Serialize(new Person { Name = "Loaded", Age = 42 });
        handler.ResponseContentType = "application/x-protobuf";

        var result = await client.GetAsync<Person>("/people/42");

        Assert.IsNotNull(result);
        Assert.AreEqual("Loaded", result.Name);
        Assert.AreEqual(42, result.Age);
    }

    [TestMethod]
    public async Task BinarySerializer_PostWithoutResponseType_StillSendsBinaryBody()
    {
        var (client, handler) = CreateProtobufSut();

        await client.PostAsync("/people", new Person { Name = "Alice", Age = 30 });

        Assert.IsNotNull(handler.LastRequestBytes);
        Assert.IsNotEmpty(handler.LastRequestBytes);
        var sent = new ProtobufSerializer().Deserialize<Person>(handler.LastRequestBytes);
        Assert.AreEqual("Alice", sent?.Name);
    }
}
