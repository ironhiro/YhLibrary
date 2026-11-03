using System.Text;
using System.Xml;
using SystemXml = System.Xml.Serialization;

namespace YhLibrary.Serialization;

public sealed class XmlSerializer : ISerializer
{
    private readonly XmlWriterSettings _writerSettings;
    private readonly XmlReaderSettings _readerSettings;
    private readonly SystemXml.XmlSerializerNamespaces _namespaces;

    public XmlSerializer()
        : this(CreateDefaultWriterSettings(), CreateDefaultReaderSettings(), CreateDefaultNamespaces())
    {
    }

    public XmlSerializer(
        XmlWriterSettings writerSettings,
        XmlReaderSettings readerSettings,
        SystemXml.XmlSerializerNamespaces namespaces)
    {
        _writerSettings = writerSettings;
        _readerSettings = readerSettings;
        _namespaces = namespaces;
    }

    public string ContentType => "application/xml";

    public string Serialize<T>(T value)
    {
        var serializer = new SystemXml.XmlSerializer(typeof(T));
        using var stringWriter = new Utf8StringWriter();
        using var xmlWriter = XmlWriter.Create(stringWriter, _writerSettings);
        serializer.Serialize(xmlWriter, value, _namespaces);
        return stringWriter.ToString();
    }

    public T? Deserialize<T>(string data)
    {
        var serializer = new SystemXml.XmlSerializer(typeof(T));
        using var stringReader = new StringReader(data);
        using var xmlReader = XmlReader.Create(stringReader, _readerSettings);
        return (T?)serializer.Deserialize(xmlReader);
    }

    public static XmlWriterSettings CreateDefaultWriterSettings() => new()
    {
        Indent = false,
        OmitXmlDeclaration = false,
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
    };

    public static XmlReaderSettings CreateDefaultReaderSettings() => new()
    {
        IgnoreWhitespace = true,
        IgnoreComments = true,
    };

    public static SystemXml.XmlSerializerNamespaces CreateDefaultNamespaces()
    {
        var namespaces = new SystemXml.XmlSerializerNamespaces();
        namespaces.Add(string.Empty, string.Empty);
        return namespaces;
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
