using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Serialization;
using JsonSerializer = YhLibrary.Serialization.JsonSerializer;
using XmlSerializer = YhLibrary.Serialization.XmlSerializer;
using MessagePackSerializer = YhLibrary.Serialization.MessagePackSerializer;

namespace YhLibrary.WpfDemo.Tabs;

public partial class SerializationTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<SerializationTab>();

    public SerializationTab()
    {
        InitializeComponent();
        // Initial sample is JSON (matches SelectedIndex=0). SelectionChanged refreshes when user picks another format.
        InputBox.Text = SampleFor("JSON");
    }

    public class Person
    {
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
    }

    private void OnSerializerChanged(object sender, SelectionChangedEventArgs e)
    {
        // Combo can fire SelectionChanged before InputBox exists (during XAML init); guard with null check.
        if (InputBox is null) return;
        InputBox.Text = SampleFor(SelectedFormat());
        StatusLabel.Text = $"Sample input loaded for {SelectedFormat()}";
    }

    private void OnSerializeSampleClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var sample = new Person { Name = "Alice", Age = 30 };
            var (label, output) = SerializeSample(sample);
            OutputBox.Text = output;
            StatusLabel.Text = $"Serialized via {label}";
            Logger.Information("Serialized sample with {Format} ({Bytes} chars)", label, output.Length);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void OnRoundTripClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var (label, roundTripped) = RoundTrip(InputBox.Text);
            OutputBox.Text = roundTripped;
            StatusLabel.Text = $"Round-tripped via {label}";
            Logger.Information("Round-tripped via {Format}", label);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private string SelectedFormat() => ((ComboBoxItem)SerializerCombo.SelectedItem).Content?.ToString() ?? "JSON";

    private string SampleFor(string format) => format switch
    {
        "JSON" => new JsonSerializer().Serialize(SamplePerson()),
        "XML" => new XmlSerializer().Serialize(SamplePerson()),
        "YAML" => new YamlSerializer().Serialize(SamplePerson()),
        "Protobuf (binary)" => FormatHex(new ProtobufSerializer().Serialize($"{SamplePerson().Name}/{SamplePerson().Age}")),
        "MessagePack (binary)" => FormatHex(new MessagePackSerializer().Serialize(SamplePerson())),
        _ => string.Empty,
    };

    private static Person SamplePerson() => new() { Name = "Alice", Age = 30 };

    private (string label, string output) SerializeSample(Person person)
    {
        return SelectedFormat() switch
        {
            "JSON" => ("JSON", new JsonSerializer().Serialize(person)),
            "XML" => ("XML", new XmlSerializer().Serialize(person)),
            "YAML" => ("YAML", new YamlSerializer().Serialize(person)),
            // protobuf-net needs [ProtoContract] — sample Person doesn't have it, demo with a string.
            "Protobuf (binary)" => ("Protobuf", FormatHex(new ProtobufSerializer().Serialize($"{person.Name}/{person.Age}"))),
            "MessagePack (binary)" => ("MessagePack", FormatHex(new MessagePackSerializer().Serialize(person))),
            _ => throw new InvalidOperationException("unknown serializer"),
        };
    }

    private (string label, string output) RoundTrip(string input)
    {
        switch (SelectedFormat())
        {
            case "JSON":
            {
                var s = new JsonSerializer();
                var person = s.Deserialize<Person>(input) ?? throw new InvalidOperationException("deserialize returned null");
                return ("JSON", s.Serialize(person));
            }
            case "XML":
            {
                var s = new XmlSerializer();
                var person = s.Deserialize<Person>(input) ?? throw new InvalidOperationException("deserialize returned null");
                return ("XML", s.Serialize(person));
            }
            case "YAML":
            {
                var s = new YamlSerializer();
                var person = s.Deserialize<Person>(input) ?? throw new InvalidOperationException("deserialize returned null");
                return ("YAML", s.Serialize(person));
            }
            case "Protobuf (binary)":
            {
                var bytes = ParseHex(input);
                var s = new ProtobufSerializer();
                var value = s.Deserialize<string>(bytes) ?? throw new InvalidOperationException("deserialize returned null");
                return ("Protobuf", FormatHex(s.Serialize(value)) + $"\n\ndecoded: {value}");
            }
            case "MessagePack (binary)":
            {
                var bytes = ParseHex(input);
                var s = new MessagePackSerializer();
                var person = s.Deserialize<Person>(bytes) ?? throw new InvalidOperationException("deserialize returned null");
                return ("MessagePack", FormatHex(s.Serialize(person)) + $"\n\ndecoded: Name={person.Name}, Age={person.Age}");
            }
            default:
                throw new InvalidOperationException("unknown serializer");
        }
    }

    private static string FormatHex(byte[] data)
    {
        var sb = new StringBuilder();
        sb.Append($"[{data.Length} bytes]\n");
        for (var i = 0; i < data.Length; i++)
        {
            sb.Append($"{data[i]:X2}");
            sb.Append((i + 1) % 16 == 0 ? '\n' : ' ');
        }
        return sb.ToString();
    }

    private static byte[] ParseHex(string input)
    {
        // Strip the "[N bytes]" header line if present, then parse remaining whitespace-separated hex pairs.
        var hexOnly = string.Concat(input
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith('['))
            .SelectMany(line => line.Where(c => !char.IsWhiteSpace(c))));

        if (hexOnly.Length % 2 != 0)
        {
            throw new FormatException($"hex input has odd length ({hexOnly.Length}); expected pairs");
        }

        var bytes = new byte[hexOnly.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hexOnly.Substring(i * 2, 2), 16);
        }
        return bytes;
    }

    private void ShowError(Exception ex)
    {
        Logger.Error(ex, "Serialization tab operation failed");
        OutputBox.Text = ex.ToString();
        StatusLabel.Text = $"Error: {ex.GetType().Name}";
    }
}
