using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Safetyper.Windows;

internal sealed record DiscoveredSttServer(string Label, string EndpointUrl, string Model)
{
    public override string ToString() => $"{Label} · {EndpointUrl}";
}

internal sealed class SttClient : IDisposable
{
    public const string DefaultSttUrl = "http://127.0.0.1:8082/inference";
    public const string DefaultSttModel = "whisper-1";

    private readonly HttpClient client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
    private string endpointUrl;
    private string model;

    public SttClient(string? endpointUrl = null, string? model = null)
    {
        this.endpointUrl = NormalizeUrl(endpointUrl);
        this.model = string.IsNullOrWhiteSpace(model) ? DefaultSttModel : model.Trim();
    }

    public void Configure(string? newEndpointUrl, string? newModel)
    {
        endpointUrl = NormalizeUrl(newEndpointUrl);
        model = string.IsNullOrWhiteSpace(newModel) ? DefaultSttModel : newModel.Trim();
    }

    public static string NormalizeUrl(string? url)
    {
        var trimmed = url?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            return DefaultSttUrl;
        if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            return trimmed + "/audio/transcriptions";
        if (trimmed.EndsWith("/v1/", StringComparison.OrdinalIgnoreCase))
            return trimmed + "audio/transcriptions";
        return trimmed;
    }

    public async Task<string?> TranscribeAsync(byte[] wavAudio, CancellationToken cancellationToken)
    {
        if (wavAudio.Length == 0)
            return null;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(30));

        using var form = new MultipartFormDataContent();
        var audioContent = new ByteArrayContent(wavAudio);
        audioContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audioContent, "file", "dictation.wav");
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent("json"), "response_format");
        form.Add(new StringContent("0.0"), "temperature");

        using var response = await client.PostAsync(endpointUrl, form, cts.Token);
        response.EnsureSuccessStatusCode();
        var body = (await response.Content.ReadAsStringAsync(cts.Token)).Trim();
        if (string.IsNullOrWhiteSpace(body))
            return null;

        if (body.StartsWith('{'))
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                return textProp.GetString()?.Trim();
        }
        return body;
    }

    public async Task<IReadOnlyList<DiscoveredSttServer>> DiscoverAsync(CancellationToken cancellationToken)
    {
        var probes = new[]
        {
            ("whisper.cpp :8082", "http://127.0.0.1:8082", "/inference", "/health"),
            ("faster-whisper / Speaches :8000", "http://127.0.0.1:8000", "/v1/audio/transcriptions", "/health"),
            ("whisper-asr :9000", "http://127.0.0.1:9000", "/v1/audio/transcriptions", "/"),
            ("OpenAI-compat STT :8080", "http://127.0.0.1:8080", "/inference", "/health"),
        };

        var tasks = probes.Select(async probe =>
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromMilliseconds(1500));
                using var resp = await client.GetAsync(probe.Item2 + probe.Item4, cts.Token);
                if ((int)resp.StatusCode < 500)
                    return new DiscoveredSttServer(probe.Item1, probe.Item2 + probe.Item3, DefaultSttModel);
            }
            catch
            {
                // Port not listening
            }
            return null;
        });

        var results = await Task.WhenAll(tasks);
        return results.Where(r => r is not null).Cast<DiscoveredSttServer>().ToList();
    }

    public void Dispose() => client.Dispose();
}
