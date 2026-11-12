using System.Text.Json;
using YhLibrary.Payments.Configuration;

namespace YhLibrary.Payments.Tests;

[TestClass]
public sealed class PaymentsOptionsTests
{
    [TestMethod]
    public void FromJson_EmptyObject_UsesDefaults()
    {
        var options = PaymentsOptions.FromJson("{}");

        Assert.IsNull(options.Region);
        Assert.HasCount(0, options.Channels);
        Assert.HasCount(0, options.Methods);
        Assert.IsTrue(options.Processor.QueryOnUnknown);
    }

    [TestMethod]
    public void FromJson_NullLiteral_ThrowsJsonException()
    {
        Assert.ThrowsExactly<JsonException>(() => PaymentsOptions.FromJson("null"));
    }

    [TestMethod]
    public void FromJson_TcpAndHttpChannels_DeserializePolymorphicallyWithDefaults()
    {
        const string json = """
            {
              "channels": [
                { "type": "tcp", "name": "lan", "host": "10.0.0.5", "port": 9100 },
                { "type": "http", "name": "web", "baseAddress": "https://pg.test/v1/", "timeout": "00:00:02", },
              ],
            }
            """;

        var options = PaymentsOptions.FromJson(json);

        var tcp = Assert.IsInstanceOfType<TcpChannelOptions>(options.Channels[0]);
        Assert.AreEqual("10.0.0.5", tcp.Host);
        Assert.AreEqual(TimeSpan.FromSeconds(5), tcp.ConnectTimeout);
        var http = Assert.IsInstanceOfType<HttpChannelOptions>(options.Channels[1]);
        Assert.AreEqual(new Uri("https://pg.test/v1/"), http.BaseAddress);
        Assert.AreEqual(TimeSpan.FromSeconds(2), http.Timeout);
    }

    [TestMethod]
    public void FromJson_UnknownChannelType_Throws()
    {
        const string json = """{ "channels": [ { "type": "mdb", "name": "x" } ] }""";

        Assert.Throws<Exception>(() => PaymentsOptions.FromJson(json));
    }

    [TestMethod]
    public void FromJson_MissingRequiredHost_ThrowsJsonException()
    {
        const string json = """{ "channels": [ { "type": "tcp", "name": "lan", "port": 9100 } ] }""";

        Assert.ThrowsExactly<JsonException>(() => PaymentsOptions.FromJson(json));
    }

    [TestMethod]
    public void FromJson_RoundTrip_PreservesChannelTypeDiscriminator()
    {
        var original = new PaymentsOptions
        {
            Region = "KR",
            Channels = [new TcpChannelOptions { Name = "lan", Host = "127.0.0.1", Port = 9100 }],
            Methods = [new PaymentMethodBinding { Method = "card", Provider = "fakevan", Channel = "lan" }],
            Processor = new PaymentProcessorOptions { QueryOnUnknown = false },
        };

        var json = JsonSerializer.Serialize(original, PaymentsOptions.JsonOptions);
        var back = PaymentsOptions.FromJson(json);

        StringAssert.Contains(json, "\"type\": \"tcp\"");
        Assert.AreEqual(original.Channels[0], back.Channels[0]);
        Assert.AreEqual(original.Methods[0], back.Methods[0]);
        Assert.IsFalse(back.Processor.QueryOnUnknown);
    }

    [TestMethod]
    public async Task LoadAsync_File_ReadsOptions()
    {
        var path = Path.Combine(Path.GetTempPath(), $"payments-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{ "region": "JP" }""");
        try
        {
            var options = await PaymentsOptions.LoadAsync(path);

            Assert.AreEqual("JP", options.Region);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
