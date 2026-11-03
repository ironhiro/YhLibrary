using System.Text.Json;
using System.Text.Json.Serialization;
using MessagePack;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class JsonSerializerGapTests
{
    private record Item(string Name, int Quantity);

    [TestMethod]
    public void Serialize_RoundTripsCollection()
    {
        var sut = new JsonSerializer();
        var items = new[] { new Item("apple", 3), new Item("banana", 5) };
        var json = sut.Serialize(items);
        var result = sut.Deserialize<Item[]>(json);

        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
        Assert.AreEqual("banana", result[1].Name);
    }

    [TestMethod]
    public void Deserialize_NullLiteralYieldsNull()
    {
        var sut = new JsonSerializer();
        var result = sut.Deserialize<Item>("null");
        Assert.IsNull(result);
    }

    [TestMethod]
    public void CustomOptions_CanOptOutOfCamelCase()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = null };
        var sut = new JsonSerializer(options);
        var json = sut.Serialize(new Item("apple", 3));

        Assert.AreEqual("""{"Name":"apple","Quantity":3}""", json);
    }

    [TestMethod]
    public void CustomOptions_CanKeepNulls()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        };
        var sut = new JsonSerializer(options);
        var json = sut.Serialize(new { Name = "x", Nickname = (string?)null });

        StringAssert.Contains(json, "\"nickname\":null");
    }
}

[TestClass]
public sealed class XmlSerializerGapTests
{
    public class Bag
    {
        public List<int> Items { get; set; } = [];
    }

    [TestMethod]
    public void Serialize_RoundTripsCollectionPoco()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new Bag { Items = [1, 2, 3] });
        var result = sut.Deserialize<Bag>(xml);

        Assert.IsNotNull(result);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, result.Items);
    }

    [TestMethod]
    public void CreateDefaultWriterSettings_OmitsBomMarker()
    {
        var settings = XmlSerializer.CreateDefaultWriterSettings();
        Assert.IsEmpty(settings.Encoding.GetPreamble());
    }

    [TestMethod]
    public void CreateDefaultReaderSettings_IgnoresWhitespaceAndComments()
    {
        var settings = XmlSerializer.CreateDefaultReaderSettings();
        Assert.IsTrue(settings.IgnoreWhitespace);
        Assert.IsTrue(settings.IgnoreComments);
    }
}

[TestClass]
public sealed class ProtobufSerializerGapTests
{
    [ProtoBuf.ProtoContract]
    public class Empty { }

    [ProtoBuf.ProtoContract]
    public class WithText
    {
        [ProtoBuf.ProtoMember(1)] public string? Text { get; set; }
    }

    [TestMethod]
    public void Serialize_EmptyObject_ProducesZeroBytes()
    {
        var sut = new ProtobufSerializer();
        var bytes = sut.Serialize(new Empty());
        Assert.IsEmpty(bytes);
    }

    [TestMethod]
    public void Deserialize_EmptyBuffer_ReturnsDefaults()
    {
        var sut = new ProtobufSerializer();
        var result = sut.Deserialize<WithText>([]);

        Assert.IsNotNull(result);
        Assert.IsNull(result.Text);
    }

    [TestMethod]
    public void RoundTrips_NonAsciiText()
    {
        var sut = new ProtobufSerializer();
        var bytes = sut.Serialize(new WithText { Text = "안녕하세요 🌏" });
        var result = sut.Deserialize<WithText>(bytes);

        Assert.IsNotNull(result);
        Assert.AreEqual("안녕하세요 🌏", result.Text);
    }
}

[TestClass]
public sealed class MessagePackSerializerGapTests
{
    public class UnattributedPerson
    {
        public string Name { get; set; } = string.Empty;
    }

    [TestMethod]
    public void StandardOptions_ThrowsOnAttributeFreePoco()
    {
        var sut = new MessagePackSerializer(MessagePackSerializerOptions.Standard);
        Assert.ThrowsExactly<MessagePackSerializationException>(
            () => sut.Serialize(new UnattributedPerson { Name = "x" }));
    }

    [TestMethod]
    public void DefaultOptions_RoundTripsCollection()
    {
        var sut = new MessagePackSerializer();
        var people = new[]
        {
            new UnattributedPerson { Name = "a" },
            new UnattributedPerson { Name = "b" },
        };
        var bytes = sut.Serialize(people);
        var result = sut.Deserialize<UnattributedPerson[]>(bytes);

        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
        Assert.AreEqual("b", result[1].Name);
    }
}

[TestClass]
public sealed class YamlSerializerGapTests
{
    public class Item
    {
        public string Name { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }

    [TestMethod]
    public void DefaultSerializerFactory_ReturnsFreshInstances()
    {
        var a = YamlSerializer.CreateDefaultSerializer();
        var b = YamlSerializer.CreateDefaultSerializer();
        Assert.AreNotSame(a, b);
    }

    [TestMethod]
    public void DefaultDeserializerFactory_ReturnsFreshInstances()
    {
        var a = YamlSerializer.CreateDefaultDeserializer();
        var b = YamlSerializer.CreateDefaultDeserializer();
        Assert.AreNotSame(a, b);
    }

    [TestMethod]
    public void RoundTrips_Collection()
    {
        var sut = new YamlSerializer();
        var items = new[] { new Item { Name = "apple", Quantity = 3 } };
        var yaml = sut.Serialize(items);
        var result = sut.Deserialize<Item[]>(yaml);

        Assert.IsNotNull(result);
        Assert.HasCount(1, result);
        Assert.AreEqual("apple", result[0].Name);
        Assert.AreEqual(3, result[0].Quantity);
    }

    [TestMethod]
    public void CustomSerializer_CanProducePascalCaseKeys()
    {
        var serializer = new SerializerBuilder()
            .WithNamingConvention(PascalCaseNamingConvention.Instance)
            .Build();
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(PascalCaseNamingConvention.Instance)
            .Build();
        var sut = new YamlSerializer(serializer, deserializer);

        var yaml = sut.Serialize(new Item { Name = "x", Quantity = 1 });
        StringAssert.Contains(yaml, "Name:");
        StringAssert.Contains(yaml, "Quantity:");
    }
}
