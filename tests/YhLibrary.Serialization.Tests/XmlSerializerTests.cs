using System.Xml;

namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class XmlSerializerTests
{
    public class Person
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }

    public class OptionalPerson
    {
        public string Name { get; set; } = string.Empty;
        public string? Nickname { get; set; }
    }

    [TestMethod]
    public void ContentType_IsApplicationXml()
    {
        var sut = new XmlSerializer();
        Assert.AreEqual("application/xml", sut.ContentType);
    }

    [TestMethod]
    public void Serialize_ProducesXmlDeclarationByDefault()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new Person { Name = "Alice", Age = 30 });
        StringAssert.StartsWith(xml, "<?xml");
    }

    [TestMethod]
    public void Serialize_OmitsXsiAndXsdNamespacesByDefault()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new Person { Name = "Alice", Age = 30 });
        Assert.DoesNotContain("xsi", xml);
        Assert.DoesNotContain("xsd", xml);
    }

    [TestMethod]
    public void Serialize_IsCompactByDefault()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new Person { Name = "Alice", Age = 30 });
        Assert.DoesNotContain("\n  ", xml);
    }

    [TestMethod]
    public void Deserialize_RoundTripsPoco()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new Person { Name = "Bob", Age = 25 });
        var result = sut.Deserialize<Person>(xml);

        Assert.IsNotNull(result);
        Assert.AreEqual("Bob", result.Name);
        Assert.AreEqual(25, result.Age);
    }

    [TestMethod]
    public void Deserialize_HandlesMissingOptionalElement()
    {
        var sut = new XmlSerializer();
        var xml = sut.Serialize(new OptionalPerson { Name = "Dan", Nickname = null });
        var result = sut.Deserialize<OptionalPerson>(xml);

        Assert.IsNotNull(result);
        Assert.AreEqual("Dan", result.Name);
        Assert.IsNull(result.Nickname);
    }

    [TestMethod]
    public void CreateDefaultWriterSettings_ReturnsFreshInstance()
    {
        var a = XmlSerializer.CreateDefaultWriterSettings();
        var b = XmlSerializer.CreateDefaultWriterSettings();

        Assert.AreNotSame(a, b);
        a.Indent = true;
        Assert.IsFalse(b.Indent);
    }

    [TestMethod]
    public void CreateDefaultReaderSettings_ReturnsFreshInstance()
    {
        var a = XmlSerializer.CreateDefaultReaderSettings();
        var b = XmlSerializer.CreateDefaultReaderSettings();

        Assert.AreNotSame(a, b);
    }

    [TestMethod]
    public void CreateDefaultNamespaces_ReturnsFreshInstance()
    {
        var a = XmlSerializer.CreateDefaultNamespaces();
        var b = XmlSerializer.CreateDefaultNamespaces();

        Assert.AreNotSame(a, b);
    }

    [TestMethod]
    public void Serialize_RespectsCustomIndentSetting()
    {
        var writerSettings = XmlSerializer.CreateDefaultWriterSettings();
        writerSettings.Indent = true;
        var sut = new XmlSerializer(
            writerSettings,
            XmlSerializer.CreateDefaultReaderSettings(),
            XmlSerializer.CreateDefaultNamespaces());

        var xml = sut.Serialize(new Person { Name = "Alice", Age = 30 });

        StringAssert.Contains(xml, "\n");
    }

    [TestMethod]
    public void Serialize_CanOmitXmlDeclarationViaSettings()
    {
        var writerSettings = XmlSerializer.CreateDefaultWriterSettings();
        writerSettings.OmitXmlDeclaration = true;
        var sut = new XmlSerializer(
            writerSettings,
            XmlSerializer.CreateDefaultReaderSettings(),
            XmlSerializer.CreateDefaultNamespaces());

        var xml = sut.Serialize(new Person { Name = "Alice", Age = 30 });

        Assert.DoesNotStartWith("<?xml", xml);
    }
}
