using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using Serilog;
using YhLibrary.Http;
using JsonSerializer = YhLibrary.Serialization.JsonSerializer;

namespace YhLibrary.WpfDemo.Tabs;

public partial class HttpTab : UserControl
{
    private static readonly ILogger Logger = Log.ForContext<HttpTab>();
    private static readonly HttpClient SharedHttpClient = new();

    private readonly ObservableCollection<KeyValueRow> _params = new();
    private readonly ObservableCollection<KeyValueRow> _headers = new();
    private string _lastResponseBodyText = string.Empty;
    private string? _lastResponseContentType;

    public HttpTab()
    {
        InitializeComponent();
        ParamsGrid.ItemsSource = _params;
        HeadersGrid.ItemsSource = _headers;
        UpdateBodyEnabledState();
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        SendButton.IsEnabled = false;
        StatusLabel.Text = "Sending...";
        TimeLabel.Text = "—";
        SizeLabel.Text = "—";
        ResponseBodyBox.Text = string.Empty;
        ResponseHeadersBox.Text = string.Empty;
        ResponseRawBox.Text = string.Empty;

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var client = new ApiClient(SharedHttpClient, new JsonSerializer());
            if (!string.IsNullOrWhiteSpace(TokenBox.Text))
            {
                client.SetBearerToken(TokenBox.Text.Trim());
            }
            else
            {
                client.ClearAuthorization();
            }

            using var request = BuildRequest();
            Logger.Information("HTTP {Method} {Url}", request.Method, request.RequestUri);

            using var response = await client.SendRawAsync(request);
            stopwatch.Stop();

            var bodyBytes = await response.Content.ReadAsByteArrayAsync();
            _lastResponseBodyText = Encoding.UTF8.GetString(bodyBytes);
            _lastResponseContentType = response.Content.Headers.ContentType?.MediaType;

            StatusLabel.Text = $"{(int)response.StatusCode} {response.ReasonPhrase}";
            TimeLabel.Text = $"{stopwatch.ElapsedMilliseconds} ms";
            SizeLabel.Text = FormatSize(bodyBytes.Length);

            ResponseHeadersBox.Text = FormatHeaders(response);
            ResponseRawBox.Text = BuildRawDump(response, _lastResponseBodyText);
            RenderBody();

            Logger.Information("HTTP {Method} {Url} -> {Status} in {Ms} ms",
                request.Method, request.RequestUri, (int)response.StatusCode, stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            Logger.Error(ex, "HTTP request failed");
            StatusLabel.Text = $"Error: {ex.GetType().Name}";
            TimeLabel.Text = $"{stopwatch.ElapsedMilliseconds} ms";
            ResponseBodyBox.Text = ex.ToString();
        }
        finally
        {
            SendButton.IsEnabled = true;
        }
    }

    private HttpRequestMessage BuildRequest()
    {
        var method = new HttpMethod(((ComboBoxItem)MethodCombo.SelectedItem).Content!.ToString()!);
        var uri = MergeQueryParameters(UrlBox.Text.Trim(), _params);
        var request = new HttpRequestMessage(method, uri);

        var bodyMode = ((ComboBoxItem)BodyModeCombo.SelectedItem).Content!.ToString();
        HttpContent? content = bodyMode switch
        {
            "raw" => BuildRawContent(),
            "x-www-form-urlencoded" => BuildFormUrlEncodedContent(),
            _ => null,
        };
        if (content is not null)
        {
            request.Content = content;
        }

        // Apply user-supplied headers AFTER content is attached so Content-* headers can land on Content.
        foreach (var row in _headers)
        {
            if (string.IsNullOrWhiteSpace(row.Key)) continue;
            ApplyHeader(request, row.Key.Trim(), row.Value ?? string.Empty);
        }

        return request;
    }

    private HttpContent BuildRawContent()
    {
        var contentType = (ContentTypeCombo.Text ?? "application/json").Trim();
        var content = new StringContent(BodyBox.Text ?? string.Empty, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType) { CharSet = "utf-8" };
        return content;
    }

    private HttpContent BuildFormUrlEncodedContent()
    {
        var pairs = (BodyBox.Text ?? string.Empty)
            .Split(new[] { '\n', '&' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && line.Contains('='))
            .Select(line =>
            {
                var idx = line.IndexOf('=');
                return new KeyValuePair<string, string>(line[..idx], line[(idx + 1)..]);
            });
        return new FormUrlEncodedContent(pairs);
    }

    private static Uri MergeQueryParameters(string url, ObservableCollection<KeyValueRow> rows)
    {
        var activeRows = rows.Where(r => !string.IsNullOrWhiteSpace(r.Key)).ToList();
        if (activeRows.Count == 0)
        {
            return new Uri(url, UriKind.RelativeOrAbsolute);
        }

        var builder = new UriBuilder(url);
        var query = HttpUtility.ParseQueryString(builder.Query);
        foreach (var row in activeRows)
        {
            query[row.Key!.Trim()] = row.Value ?? string.Empty;
        }
        builder.Query = query.ToString();
        return builder.Uri;
    }

    private static void ApplyHeader(HttpRequestMessage request, string name, string value)
    {
        if (request.Content is not null && request.Content.Headers.TryAddWithoutValidation(name, value))
        {
            return;
        }
        request.Headers.TryAddWithoutValidation(name, value);
    }

    private static string FormatHeaders(HttpResponseMessage response)
    {
        var sb = new StringBuilder();
        foreach (var header in response.Headers)
        {
            sb.AppendLine($"{header.Key}: {string.Join(", ", header.Value)}");
        }
        foreach (var header in response.Content.Headers)
        {
            sb.AppendLine($"{header.Key}: {string.Join(", ", header.Value)}");
        }
        return sb.ToString();
    }

    private static string BuildRawDump(HttpResponseMessage response, string body)
    {
        var sb = new StringBuilder();
        sb.Append("HTTP/").Append(response.Version).Append(' ')
          .Append((int)response.StatusCode).Append(' ').AppendLine(response.ReasonPhrase);
        sb.Append(FormatHeaders(response));
        sb.AppendLine();
        sb.Append(body);
        return sb.ToString();
    }

    private static string FormatSize(int bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F2} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    private void OnBodyModeChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateBodyEnabledState();
    }

    private void UpdateBodyEnabledState()
    {
        if (BodyModeCombo?.SelectedItem is not ComboBoxItem item || BodyBox is null) return;
        var mode = item.Content?.ToString();
        BodyBox.IsEnabled = mode != "none";
        if (ContentTypeCombo is not null)
        {
            ContentTypeCombo.IsEnabled = mode == "raw";
        }
    }

    private void OnBodyViewChanged(object sender, RoutedEventArgs e)
    {
        RenderBody();
    }

    private void RenderBody()
    {
        if (ResponseBodyBox is null) return;
        if (PrettyRadio?.IsChecked == true && IsJsonContentType(_lastResponseContentType))
        {
            ResponseBodyBox.Text = TryPrettyPrintJson(_lastResponseBodyText);
        }
        else
        {
            ResponseBodyBox.Text = _lastResponseBodyText;
        }
    }

    private static bool IsJsonContentType(string? contentType) =>
        contentType is not null && contentType.Contains("json", StringComparison.OrdinalIgnoreCase);

    private static string TryPrettyPrintJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return body;
        try
        {
            var options = JsonSerializer.CreateDefaultOptions();
            options.WriteIndented = true;
            var serializer = new JsonSerializer(options);
            var doc = serializer.Deserialize<object>(body);
            return doc is null ? body : serializer.Serialize(doc);
        }
        catch
        {
            return body;
        }
    }

    public sealed class KeyValueRow : INotifyPropertyChanged
    {
        private string? _key;
        private string? _value;

        public string? Key
        {
            get => _key;
            set { _key = value; OnPropertyChanged(nameof(Key)); }
        }

        public string? Value
        {
            get => _value;
            set { _value = value; OnPropertyChanged(nameof(Value)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
