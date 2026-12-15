using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Safetyper.Windows;

internal sealed record DiscoveredSttServer(string Label, string EndpointUrl, string Model)
{
    public override string ToString() => $"{Label} · {EndpointUrl}";
}

internal sealed record VoiceModelDownloadProgress(string Status, int Percent, float DownloadedMb, float TotalMb, string? Error);

internal sealed record VoiceEngineModel(
    string Id,
    string Name,
    string Description,
    int SizeMb,
    bool Installed,
    bool Active,
    VoiceModelDownloadProgress? Download);

internal sealed record VoiceEngineModelsResponse(string ModelsDir, string? ActiveModel, IReadOnlyList<VoiceEngineModel> Models);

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

    public async Task<VoiceEngineModelsResponse?> GetVoiceEngineModelsAsync(CancellationToken cancellationToken)
    {
        var baseUri = BaseOrigin();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var resp = await client.GetAsync(baseUri + "/v1/models", cts.Token);
            if (!resp.IsSuccessStatusCode)
                return null;
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(cts.Token), cancellationToken: cts.Token);
            var root = doc.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;

            var modelsDir = root.TryGetProperty("models_dir", out var md) ? md.GetString() ?? "" : "";
            var activeModel = root.TryGetProperty("active_model", out var am) && am.ValueKind == JsonValueKind.String ? am.GetString() : null;
            var list = new List<VoiceEngineModel>();
            foreach (var item in data.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var pId) ? pId.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                var name = item.TryGetProperty("name", out var pName) ? pName.GetString() ?? id : id;
                var desc = item.TryGetProperty("description", out var pDesc) ? pDesc.GetString() ?? "" : "";
                var size = item.TryGetProperty("size_mb", out var pSize) && pSize.TryGetInt32(out var s) ? s : 0;
                var installed = item.TryGetProperty("installed", out var pInst) && pInst.ValueKind == JsonValueKind.True;
                var active = item.TryGetProperty("active", out var pAct) && pAct.ValueKind == JsonValueKind.True;
                VoiceModelDownloadProgress? dl = null;
                if (item.TryGetProperty("download", out var pDl) && pDl.ValueKind == JsonValueKind.Object)
                {
                    dl = new VoiceModelDownloadProgress(
                        pDl.TryGetProperty("status", out var st) ? st.GetString() ?? "" : "",
                        pDl.TryGetProperty("percent", out var pc) && pc.TryGetInt32(out var pct) ? pct : 0,
                        pDl.TryGetProperty("downloaded_mb", out var dm) && dm.TryGetSingle(out var dmf) ? dmf : 0f,
                        pDl.TryGetProperty("total_mb", out var tm) && tm.TryGetSingle(out var tmf) ? tmf : 0f,
                        pDl.TryGetProperty("error", out var er) && er.ValueKind == JsonValueKind.String ? er.GetString() : null);
                }
                list.Add(new VoiceEngineModel(id, name, desc, size, installed, active, dl));
            }
            return new VoiceEngineModelsResponse(modelsDir, activeModel, list);
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> StartModelDownloadAsync(string modelId, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(new { model = modelId }),
                System.Text.Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync(BaseOrigin() + "/v1/models/download", content, cancellationToken);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(bool Ok, string Detail)> SelectModelAsync(string modelId, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(new { model = modelId }),
                System.Text.Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync(BaseOrigin() + "/v1/models/select", content, cancellationToken);
            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            return resp.IsSuccessStatusCode ? (true, modelId) : (false, body);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private string BaseOrigin()
    {
        if (Uri.TryCreate(endpointUrl, UriKind.Absolute, out var uri))
            return uri.GetLeftPart(UriPartial.Authority);
        return "http://127.0.0.1:8082";
    }

    public void Dispose() => client.Dispose();
}
