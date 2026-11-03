namespace YhLibrary.Serialization;

public interface IBinarySerializer
{
    string ContentType { get; }

    byte[] Serialize<T>(T value);

    T? Deserialize<T>(byte[] data);
}
