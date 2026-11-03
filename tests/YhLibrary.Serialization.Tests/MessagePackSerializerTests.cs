using MessagePack;

namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class MessagePackSerializerTests
{
    public class Person
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }

    [MessagePackObject]
    public class AttributedPerson
    {
        [Key(0)] public string Name { get; set; } = string.Empty;
        [Key(1)] public int Age { get; set; }
    }

    [TestMethod]
    public void ContentType_IsApplicationXMsgpack()
    {
        var sut = new MessagePackSerializer();
        Assert.AreEqual("application/x-msgpack", sut.ContentType);
    }

    [TestMethod]
    public void RoundTrips_PocoWithoutAttributesViaContractlessResolver()
    {
        var sut = new MessagePackSerializer();
        var bytes = sut.Serialize(new Person { Name = "Alice", Age = 30 });
        var result = sut.Deserialize<Person>(bytes);

        Assert.IsNotNull(result);
        Assert.AreEqual("Alice", result.Name);
        Assert.AreEqual(30, result.Age);
    }

    [TestMethod]
    public void RoundTrips_AttributedTypeWithCustomOptions()
    {
        var sut = new MessagePackSerializer(MessagePackSerializerOptions.Standard);
        var bytes = sut.Serialize(new AttributedPerson { Name = "Bob", Age = 25 });
        var result = sut.Deserialize<AttributedPerson>(bytes);

        Assert.IsNotNull(result);
        Assert.AreEqual("Bob", result.Name);
        Assert.AreEqual(25, result.Age);
    }

    [TestMethod]
    public void Serialize_ProducesCompactBinary()
    {
        var sut = new MessagePackSerializer();
        var bytes = sut.Serialize(new Person { Name = "Alice", Age = 30 });

        // MessagePack should be much smaller than equivalent JSON ({"name":"Alice","age":30} = 27 bytes)
        Assert.IsLessThan(27, bytes.Length, $"expected compact encoding, got {bytes.Length} bytes");
    }

    [TestMethod]
    public void CreateDefaultOptions_ReturnsContractlessResolver()
    {
        var options = MessagePackSerializer.CreateDefaultOptions();
        var sut = new MessagePackSerializer(options);

        // Roundtripping a non-attributed POCO is the proof that contractless is wired up.
        var bytes = sut.Serialize(new Person { Name = "Carol", Age = 40 });
        var result = sut.Deserialize<Person>(bytes);

        Assert.IsNotNull(result);
        Assert.AreEqual("Carol", result.Name);
    }
}
