using System.IO;
using System.Text.Json;

namespace Safetyper.Windows;

internal enum TonePreference { Auto, Casual, Balanced, Professional, Prompt }

internal sealed record VoiceProfileData
{
    public string Name { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string SignOff { get; init; } = string.Empty;
    public string StyleRules { get; init; } = string.Empty;

    public bool HasAny =>
        !string.IsNullOrWhiteSpace(Name) ||
        !string.IsNullOrWhiteSpace(Role) ||
        !string.IsNullOrWhiteSpace(SignOff) ||
        !string.IsNullOrWhiteSpace(StyleRules);

    public string BuildPromptGuidance()
    {
        if (!HasAny)
            return string.Empty;

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Name))
            parts.Add($"Writer's name: {Name.Trim()}.");
        if (!string.IsNullOrWhiteSpace(Role))
            parts.Add($"Writer's role/context: {Role.Trim()}.");
        if (!string.IsNullOrWhiteSpace(SignOff))
            parts.Add($"Preferred email sign-off (only when drafting full emails; place after a blank line with closing and name on separate lines, e.g. 'Best,\\nName'): {SignOff.Trim()}.");
        if (!string.IsNullOrWhiteSpace(StyleRules))
            parts.Add($"Personal style rules: {StyleRules.Trim()}");
        return " Writer voice profile: " + string.Join(" ", parts);
    }
}

internal sealed class VoiceProfileStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string path;
    private VoiceProfileData data;

    public VoiceProfileStore(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            data = File.Exists(this.path)
                ? JsonSerializer.Deserialize<VoiceProfileData>(File.ReadAllText(this.path), Json) ?? new VoiceProfileData()
                : new VoiceProfileData();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            data = new VoiceProfileData();
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public VoiceProfileData Current => data;

    public void Save(VoiceProfileData next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(next, Json));
        File.Move(temp, path, overwrite: true);
        data = next;
    }

    public static TonePreference ResolveTone(WritingTarget? target, TonePreference configured)
    {
        if (configured != TonePreference.Auto)
            return configured;
        if (target is not { } scope)
            return TonePreference.Balanced;

        var app = scope.App.ToLowerInvariant();
        var site = scope.Site?.ToLowerInvariant() ?? string.Empty;

        if (app is "whatsapp" or "telegram" or "discord" ||
            site is "web.whatsapp.com" or "discord.com" or "x.com" or "twitter.com" or "instagram.com" or "reddit.com")
            return TonePreference.Casual;

        if (app is "outlook" or "olk" ||
            site is "mail.google.com" or "outlook.office.com" or "outlook.live.com" or "linkedin.com" or "www.linkedin.com")
            return TonePreference.Professional;

        if (app is "antigravity ide" or "antigravity" or "code" or "cursor" or "windsurf" ||
            site is "chatgpt.com" or "claude.ai" or "gemini.google.com" or "perplexity.ai")
            return TonePreference.Prompt;

        return TonePreference.Balanced;
    }

    public static string ToneGuidance(TonePreference tone) => tone switch
    {
        TonePreference.Casual => " Target tone: Casual and natural—keep contractions, brief phrasing, and any emojis.",
        TonePreference.Professional => " Target tone: Clear, courteous, and professional workplace prose.",
        TonePreference.Prompt => " Target tone: Structured, direct AI prompt—preserve every technical constraint and requirement clearly.",
        _ => string.Empty,
    };
}
