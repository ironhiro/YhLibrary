using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using YamlDotNetSerializer = YamlDotNet.Serialization.ISerializer;

namespace YhLibrary.Serialization;

public sealed class YamlSerializer : ISerializer
{
    private readonly YamlDotNetSerializer _serializer;
    private readonly IDeserializer _deserializer;

    public YamlSerializer()
        : this(CreateDefaultSerializer(), CreateDefaultDeserializer())
    {
    }

    public YamlSerializer(YamlDotNetSerializer serializer, IDeserializer deserializer)
    {
        _serializer = serializer;
        _deserializer = deserializer;
    }

    public string ContentType => "application/yaml";

    public string Serialize<T>(T value) => _serializer.Serialize(value);

    public T? Deserialize<T>(string data) => _deserializer.Deserialize<T>(data);

    public static YamlDotNetSerializer CreateDefaultSerializer() =>
        new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();

    public static IDeserializer CreateDefaultDeserializer() =>
        new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();
}
