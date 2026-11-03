using System.Text.Json.Serialization;
using SystemJson = System.Text.Json;

namespace YhLibrary.Serialization;

public sealed class JsonSerializer : ISerializer
{
    private readonly SystemJson.JsonSerializerOptions _options;

    public JsonSerializer() : this(CreateDefaultOptions())
    {
    }

    public JsonSerializer(SystemJson.JsonSerializerOptions options)
    {
        _options = options;
    }

    public string ContentType => "application/json";

    public string Serialize<T>(T value) =>
        SystemJson.JsonSerializer.Serialize(value, _options);

    public T? Deserialize<T>(string data) =>
        SystemJson.JsonSerializer.Deserialize<T>(data, _options);

    public static SystemJson.JsonSerializerOptions CreateDefaultOptions()
    {
        var options = new SystemJson.JsonSerializerOptions
        {
            PropertyNamingPolicy = SystemJson.JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter(SystemJson.JsonNamingPolicy.CamelCase));
        return options;
    }
}
