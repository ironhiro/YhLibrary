using ProtoBuf;

namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class ProtobufSerializerTests
{
    [ProtoContract]
    public class Person
    {
        [ProtoMember(1)] public string Name { get; set; } = string.Empty;
        [ProtoMember(2)] public int Age { get; set; }
    }

    [ProtoContract]
    public class Container
    {
        [ProtoMember(1)] public List<Person> People { get; set; } = new();
    }

    [TestMethod]
    public void ContentType_IsApplicationXProtobuf()
    {
        var sut = new ProtobufSerializer();
        Assert.AreEqual("application/x-protobuf", sut.ContentType);
    }

    [TestMethod]
    public void RoundTrips_SimpleObject()
    {
        var sut = new ProtobufSerializer();
        var bytes = sut.Serialize(new Person { Name = "Alice", Age = 30 });
        var result = sut.Deserialize<Person>(bytes);

        Assert.IsNotNull(result);
        Assert.AreEqual("Alice", result.Name);
        Assert.AreEqual(30, result.Age);
    }

    [TestMethod]
    public void RoundTrips_NestedCollection()
    {
        var sut = new ProtobufSerializer();
        var input = new Container
        {
            People =
            {
                new Person { Name = "Alice", Age = 30 },
                new Person { Name = "Bob", Age = 25 },
            },
        };

        var bytes = sut.Serialize(input);
        var result = sut.Deserialize<Container>(bytes);

        Assert.IsNotNull(result);
        Assert.HasCount(2, result.People);
        Assert.AreEqual("Bob", result.People[1].Name);
    }

    [TestMethod]
    public void Serialize_ProducesCompactBinary()
    {
        var sut = new ProtobufSerializer();
        var bytes = sut.Serialize(new Person { Name = "Alice", Age = 30 });

        // Protobuf encoding for {Name="Alice", Age=30}:
        // tag(1, length-delim)=0x0A, len=5, "Alice"=0x41,0x6C,0x69,0x63,0x65, tag(2, varint)=0x10, 30=0x1E
        // = 9 bytes total
        Assert.HasCount(9, bytes);
    }
}
