using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Safetyper.Windows;

internal enum WritingMode { Live, ShortcutOnly, Off }
internal enum RewriteProvider { Automatic, Local, Gemini, Groq }
internal enum SuggestionTiming { WhileTyping, AfterPause, SentenceEnd }

internal readonly record struct WritingTarget(IntPtr Window, string App, string? Site)
{
    public bool IsBrowser => App is "chrome" or "msedge";
    public bool UsesRichComposer => App is "whatsapp" or "slack" or "ms-teams" or "teams" or "outlook" or "olk" ||
        Site is "mail.google.com" or "chatgpt.com" or "web.whatsapp.com" or "teams.microsoft.com" or
            "teams.live.com" or "gemini.google.com" or "claude.ai" or "outlook.office.com" or "outlook.live.com" ||
        (Site?.EndsWith(".slack.com", StringComparison.Ordinal) ?? false);
}

internal sealed class WritingModes
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
    private readonly string path;
    private Rules rules;

    public WritingModes(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            rules = File.Exists(this.path) ? JsonSerializer.Deserialize<Rules>(File.ReadAllText(this.path), Json)
                ?? throw new JsonException("Writing modes are empty.") : new Rules();
            if (rules.Apps is null || rules.Sites is null || rules.ProtectedPhrases is null || rules.LocalSites is null ||
                rules.ProtectedPhrases.Length > ProtectedTerms.MaxEntries ||
                rules.ProtectedPhrases.Any(entry => string.IsNullOrWhiteSpace(entry) ||
                    entry.Length > ProtectedTerms.MaxLength || entry.Any(char.IsControl)))
                throw new JsonException("Writing modes are incomplete.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            rules = new Rules();
            Unavailable = true;
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public bool Unavailable { get; }
    public bool UseNearbyContext => !Unavailable && rules.UseNearbyContext;
    public IReadOnlyList<string> Dictionary => rules.ProtectedPhrases;
    public IReadOnlyDictionary<string, WritingMode> AppRules => rules.Apps;
    public IReadOnlyDictionary<string, WritingMode> SiteRules => rules.Sites;
    public IReadOnlyList<string> LocalOnlySites => rules.LocalSites;
    public RewriteProvider Provider => rules.Provider;
    public SuggestionTiming Timing => rules.Timing;
    public bool EmailActionsEnabled => !Unavailable && rules.EmailActionsEnabled;

    public void SetNearbyContext(bool enabled) => Save(rules with { UseNearbyContext = enabled });
    public void SetDictionary(string[] entries) => Save(rules with { ProtectedPhrases = entries });
    public void SetProvider(RewriteProvider provider) => Save(rules with { Provider = provider });
    public void SetTiming(SuggestionTiming timing) => Save(rules with { Timing = timing });
    public void SetEmailActions(bool enabled) => Save(rules with { EmailActionsEnabled = enabled });
    public bool RequiresLocal(WritingTarget target) => target.Site is { } site && IsLocalOnly(site);
    public bool IsLocalOnly(string site) => rules.LocalSites.Contains(site, StringComparer.OrdinalIgnoreCase);

    public void SetLocalOnly(string site, bool enabled)
    {
        var sites = rules.LocalSites.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (enabled)
            sites.Add(site);
        else
            sites.Remove(site);
        Save(rules with { LocalSites = sites.Order(StringComparer.Ordinal).ToArray() });
    }

    public WritingMode GetRule(bool site, string key) =>
        (site ? rules.Sites : rules.Apps).GetValueOrDefault(key, WritingMode.Live);

    public TonePreference GetTone(bool site, string key)
    {
        var map = site ? rules.SiteTones : rules.AppTones;
        return map is not null && map.TryGetValue(key, out var tone) ? tone : TonePreference.Auto;
    }

    public TonePreference EffectiveTone(WritingTarget? target)
    {
        if (target is not { } scope)
            return TonePreference.Balanced;
        var configured = scope.Site is { } site && GetTone(true, site) is var siteTone && siteTone != TonePreference.Auto
            ? siteTone
            : GetTone(false, scope.App);
        return VoiceProfileStore.ResolveTone(scope, configured);
    }

    public void SetTone(bool site, string key, TonePreference tone)
    {
        var appTones = new Dictionary<string, TonePreference>(rules.AppTones ?? new());
        var siteTones = new Dictionary<string, TonePreference>(rules.SiteTones ?? new());
        var entries = site ? siteTones : appTones;
        if (tone == TonePreference.Auto)
            entries.Remove(key);
        else
            entries[key] = tone;
        Save(rules with { AppTones = appTones, SiteTones = siteTones });
    }

    public WritingMode Effective(WritingTarget target)
    {
        if (Unavailable)
            return WritingMode.Off;
        var app = GetRule(false, target.App);
        if (target.Site is { } site)
            return (WritingMode)Math.Max((int)app, (int)GetRule(true, site));
        return target.IsBrowser && (rules.Sites.Count != 0 || rules.LocalSites.Length != 0) ? WritingMode.Off : app;
    }

    public void SetRule(bool site, string key, WritingMode mode)
    {
        var next = rules with
        {
            Apps = new Dictionary<string, WritingMode>(rules.Apps),
            Sites = new Dictionary<string, WritingMode>(rules.Sites),
        };
        var entries = site ? next.Sites : next.Apps;
        if (mode == WritingMode.Live)
            entries.Remove(key);
        else
            entries[key] = mode;

        Save(next);
    }

    private void Save(Rules next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
        File.Move(temporary, path, overwrite: true);
        rules = next;
    }

    public static string? ParseSite(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Any(char.IsWhiteSpace))
            return null;
        var candidate = address.Contains("://", StringComparison.Ordinal) ? address : "https://" + address;
        return Uri.TryCreate(candidate, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" && string.IsNullOrEmpty(uri.UserInfo) &&
            (uri.IdnHost.Contains('.') || uri.IsLoopback) ? uri.IdnHost.ToLowerInvariant() : null;
    }

    private sealed record Rules(Dictionary<string, WritingMode> Apps, Dictionary<string, WritingMode> Sites)
    {
        public Rules() : this(new(), new()) { }
        public bool UseNearbyContext { get; init; }
        public string[] ProtectedPhrases { get; init; } = [];
        public string[] LocalSites { get; init; } = [];
        public RewriteProvider Provider { get; init; }
        public SuggestionTiming Timing { get; init; }
        public bool EmailActionsEnabled { get; init; }
        public Dictionary<string, TonePreference>? AppTones { get; init; }
        public Dictionary<string, TonePreference>? SiteTones { get; init; }
    }
}
