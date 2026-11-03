namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class YamlSerializerTests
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
    public void ContentType_IsApplicationYaml()
    {
        var sut = new YamlSerializer();
        Assert.AreEqual("application/yaml", sut.ContentType);
    }

    [TestMethod]
    public void Serialize_UsesCamelCaseByDefault()
    {
        var sut = new YamlSerializer();
        var yaml = sut.Serialize(new Person { Name = "Alice", Age = 30 });

        StringAssert.Contains(yaml, "name: Alice");
        StringAssert.Contains(yaml, "age: 30");
    }

    [TestMethod]
    public void Deserialize_RoundTrips()
    {
        var sut = new YamlSerializer();
        var yaml = sut.Serialize(new Person { Name = "Bob", Age = 25 });
        var result = sut.Deserialize<Person>(yaml);

        Assert.IsNotNull(result);
        Assert.AreEqual("Bob", result.Name);
        Assert.AreEqual(25, result.Age);
    }

    [TestMethod]
    public void Serialize_OmitsNullByDefault()
    {
        var sut = new YamlSerializer();
        var yaml = sut.Serialize(new OptionalPerson { Name = "Dan", Nickname = null });

        Assert.DoesNotContain("nickname", yaml);
    }

    [TestMethod]
    public void Deserialize_IgnoresUnmatchedProperties()
    {
        var sut = new YamlSerializer();
        const string yaml = "name: Eve\nage: 22\nextraField: ignored";

        var result = sut.Deserialize<Person>(yaml);

        Assert.IsNotNull(result);
        Assert.AreEqual("Eve", result.Name);
        Assert.AreEqual(22, result.Age);
    }
}
