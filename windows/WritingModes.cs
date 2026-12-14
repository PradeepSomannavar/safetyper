using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Safetyper.Windows;

internal enum WritingMode { Live, ShortcutOnly, Off }

internal readonly record struct WritingTarget(IntPtr Window, string App, string? Site)
{
    public bool IsBrowser => App is "chrome" or "msedge";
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
            if (rules.Apps is null || rules.Sites is null)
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

    public WritingMode GetRule(bool site, string key) =>
        (site ? rules.Sites : rules.Apps).GetValueOrDefault(key, WritingMode.Live);

    public WritingMode Effective(WritingTarget target)
    {
        if (Unavailable)
            return WritingMode.Off;
        var app = GetRule(false, target.App);
        if (target.Site is { } site)
            return (WritingMode)Math.Max((int)app, (int)GetRule(true, site));
        return target.IsBrowser && rules.Sites.Count != 0 ? WritingMode.Off : app;
    }

    public void SetRule(bool site, string key, WritingMode mode)
    {
        var next = new Rules(new Dictionary<string, WritingMode>(rules.Apps),
            new Dictionary<string, WritingMode>(rules.Sites));
        var entries = site ? next.Sites : next.Apps;
        if (mode == WritingMode.Live)
            entries.Remove(key);
        else
            entries[key] = mode;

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
    }
}
