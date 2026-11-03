namespace YhLibrary.Serialization.Tests;

[TestClass]
public sealed class JsonSerializerTests
{
    private record Person(string Name, int Age);

    private record OptionalPerson(string Name, string? Nickname, int? Age);

    private enum Status
    {
        Active,
        InProgress,
        Completed,
    }

    private record Task(string Title, Status Status);

    [TestMethod]
    public void ContentType_IsApplicationJson()
    {
        var sut = new JsonSerializer();
        Assert.AreEqual("application/json", sut.ContentType);
    }

    [TestMethod]
    public void Serialize_UsesCamelCaseByDefault()
    {
        var sut = new JsonSerializer();
        var json = sut.Serialize(new Person("Alice", 30));
        Assert.AreEqual("""{"name":"Alice","age":30}""", json);
    }

    [TestMethod]
    public void Deserialize_RoundTripsRecord()
    {
        var sut = new JsonSerializer();
        var json = sut.Serialize(new Person("Bob", 25));
        var result = sut.Deserialize<Person>(json);

        Assert.IsNotNull(result);
        Assert.AreEqual("Bob", result.Name);
        Assert.AreEqual(25, result.Age);
    }

    [TestMethod]
    public void Deserialize_IsCaseInsensitive()
    {
        var sut = new JsonSerializer();
        var result = sut.Deserialize<Person>("""{"NAME":"Carol","AGE":40}""");

        Assert.IsNotNull(result);
        Assert.AreEqual("Carol", result.Name);
        Assert.AreEqual(40, result.Age);
    }

    [TestMethod]
    public void Serialize_OmitsNullProperties()
    {
        var sut = new JsonSerializer();
        var json = sut.Serialize(new OptionalPerson("Dan", Nickname: null, Age: null));
        Assert.AreEqual("""{"name":"Dan"}""", json);
    }

    [TestMethod]
    public void Serialize_KeepsNonNullOptionalProperties()
    {
        var sut = new JsonSerializer();
        var json = sut.Serialize(new OptionalPerson("Eve", Nickname: "E", Age: 22));
        Assert.AreEqual("""{"name":"Eve","nickname":"E","age":22}""", json);
    }

    [TestMethod]
    public void Serialize_WritesEnumAsCamelCaseString()
    {
        var sut = new JsonSerializer();
        var json = sut.Serialize(new Task("Write tests", Status.InProgress));
        Assert.AreEqual("""{"title":"Write tests","status":"inProgress"}""", json);
    }

    [TestMethod]
    public void Deserialize_ReadsEnumFromString()
    {
        var sut = new JsonSerializer();
        var result = sut.Deserialize<Task>("""{"title":"Ship it","status":"completed"}""");

        Assert.IsNotNull(result);
        Assert.AreEqual(Status.Completed, result.Status);
    }

    [TestMethod]
    public void CreateDefaultOptions_ReturnsFreshInstance()
    {
        var a = JsonSerializer.CreateDefaultOptions();
        var b = JsonSerializer.CreateDefaultOptions();

        Assert.AreNotSame(a, b);
        a.WriteIndented = true;
        Assert.IsFalse(b.WriteIndented);
    }

    [TestMethod]
    public void Serialize_RespectsCustomOptions()
    {
        var options = JsonSerializer.CreateDefaultOptions();
        options.WriteIndented = true;
        var sut = new JsonSerializer(options);

        var json = sut.Serialize(new Person("Alice", 30));

        StringAssert.Contains(json, "\n");
    }
}
