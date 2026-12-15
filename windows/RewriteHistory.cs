using System.IO;
using System.Text.Json;

namespace Safetyper.Windows;

internal sealed record RewriteHistoryEntry(
    DateTimeOffset Timestamp,
    string Source,
    string Action,
    string Provider,
    long ElapsedMs,
    string Original,
    string Rewritten);

internal sealed class RewriteHistory
{
    public const int MaxEntries = 50;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string path;
    private readonly List<RewriteHistoryEntry> entries;

    public RewriteHistory(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            var loaded = File.Exists(this.path)
                ? JsonSerializer.Deserialize<List<RewriteHistoryEntry>>(File.ReadAllText(this.path), Json)
                : null;
            entries = loaded is not null ? loaded.Take(MaxEntries).ToList() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            entries = [];
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public IReadOnlyList<RewriteHistoryEntry> Entries => entries;

    public void Add(RewriteHistoryEntry entry)
    {
        entries.Insert(0, entry);
        if (entries.Count > MaxEntries)
            entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);
        Save();
    }

    public void Clear()
    {
        entries.Clear();
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(entries, Json));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }
}
