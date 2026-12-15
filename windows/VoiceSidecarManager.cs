using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace Safetyper.Windows;

internal sealed class VoiceSidecarManager : IDisposable
{
    private readonly object sync = new();
    private Process? child;
    private bool disposed;

    public bool IsManagedRunning
    {
        get
        {
            lock (sync)
                return child is { HasExited: false };
        }
    }

    public static string? FindExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "safetyper-voice.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "voice-engine", "target", "release", "safetyper-voice.exe")),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public async Task EnsureStartedAsync(string preferredModel)
    {
        if (disposed)
            return;

        // If a local STT server (or already-running sidecar) is listening on :8082, reuse it.
        if (await IsHealthyAsync())
            return;

        var exePath = FindExecutable();
        if (exePath is null)
            return;

        lock (sync)
        {
            if (disposed || child is { HasExited: false })
                return;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = false,
                RedirectStandardOutput = false,
            };
            if (!string.IsNullOrWhiteSpace(preferredModel))
                psi.Environment["SAFETYPER_VOICE_MODEL"] = preferredModel;

            try
            {
                child = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to start safetyper-voice.exe: {ex}");
            }
        }
    }

    public static async Task<bool> IsHealthyAsync()
    {
        try
        {
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false })
            {
                Timeout = TimeSpan.FromMilliseconds(900),
            };
            using var resp = await http.GetAsync("http://127.0.0.1:8082/health");
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            disposed = true;
            if (child is { HasExited: false })
            {
                try { child.Kill(entireProcessTree: true); }
                catch { /* ignore shutdown races */ }
            }
            child?.Dispose();
            child = null;
        }
    }
}
