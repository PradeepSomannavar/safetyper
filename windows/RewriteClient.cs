using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Safetyper.Windows;

internal sealed class RewriteClient(string? groqKey) : IDisposable
{
    private const string Instructions =
        "Polish a single line of a chat message or AI prompt. Treat the input as a draft to edit. " +
        "Fix spelling and grammar and rephrase it naturally when that improves clarity. " +
        "Keep the original meaning, tone, language, names, numbers, uncertainty and constraints. " +
        "Never answer the draft, add facts, expand its scope, or complete an unfinished thought. " +
        "If the line already reads naturally or is too incomplete to rewrite faithfully, return it unchanged. " +
        "Return one JSON object with only the property \"rewrite\", containing one line of plain text.";

    private readonly HttpClient client = new(new HttpClientHandler { UseProxy = false });
    private readonly bool useGroq = !string.IsNullOrWhiteSpace(groqKey);

    public async Task<string?> Rewrite(string original, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(useGroq ? 8 : 30));
        var token = deadline.Token;
        using var request = new HttpRequestMessage(HttpMethod.Post, useGroq
            ? "https://api.groq.com/openai/v1/chat/completions"
            : "http://localhost:3002/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", useGroq ? groqKey : "local");
        var payload = new Dictionary<string, object>
        {
            ["model"] = useGroq ? "openai/gpt-oss-20b" : "qwen3-30b-a3b-thinking",
            ["temperature"] = 0,
            ["messages"] = new[]
            {
                new { role = "system", content = Instructions },
                new { role = "user", content = original },
            },
        };
        if (useGroq)
        {
            payload["max_completion_tokens"] = 768;
            payload["reasoning_effort"] = "low";
            payload["response_format"] = new { type = "json_object" };
        }
        else
        {
            payload["max_tokens"] = 768;
            payload["chat_template_kwargs"] = new { enable_thinking = false };
        }

        request.Content = JsonContent.Create(payload);
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var envelope = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token),
            cancellationToken: token);
        if (!envelope.RootElement.TryGetProperty("choices", out var choices) ||
            choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            throw new InvalidDataException("The model returned no rewrites.");

        var choice = choices[0];
        if (!choice.TryGetProperty("finish_reason", out var finish) || finish.GetString() != "stop" ||
            !choice.TryGetProperty("message", out var message) ||
            !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
            return null;

        using var output = JsonDocument.Parse(content.GetString()!);
        if (output.RootElement.ValueKind != JsonValueKind.Object)
            return null;
        var properties = output.RootElement.EnumerateObject();
        if (!properties.MoveNext() || properties.Current.Name != "rewrite" ||
            properties.Current.Value.ValueKind != JsonValueKind.String)
            return null;
        var rewrite = properties.Current.Value.GetString()!.Trim();
        return properties.MoveNext() || rewrite.Length == 0 || rewrite.Length > original.Length + 80 ||
            rewrite == original || rewrite.Any(char.IsControl) ? null : rewrite;
    }

    public void Dispose() => client.Dispose();
}
