using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Safetyper.Windows;

internal sealed class ProviderSettings
{
    public const string DefaultLocalUrl = "http://localhost:3002/v1/chat/completions";
    public const string DefaultLocalModel = "qwen3-30b-a3b-thinking";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string path;
    private StoredSettings data;

    public ProviderSettings(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            data = File.Exists(this.path)
                ? JsonSerializer.Deserialize<StoredSettings>(File.ReadAllText(this.path), Json) ?? new StoredSettings()
                : new StoredSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            data = new StoredSettings();
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public string LocalUrl => string.IsNullOrWhiteSpace(data.LocalUrl) ? DefaultLocalUrl : data.LocalUrl.Trim();
    public string LocalModel => string.IsNullOrWhiteSpace(data.LocalModel) ? DefaultLocalModel : data.LocalModel.Trim();
    public string SttUrl => string.IsNullOrWhiteSpace(data.SttUrl) ? SttClient.DefaultSttUrl : data.SttUrl.Trim();
    public string SttModel => string.IsNullOrWhiteSpace(data.SttModel) ? SttClient.DefaultSttModel : data.SttModel.Trim();
    public string PushToTalkKey => string.IsNullOrWhiteSpace(data.PushToTalkKey) ? "RightAlt" : data.PushToTalkKey.Trim();

    public string? SavedGeminiKey => Unprotect(data.GeminiKeyProtected);
    public string? SavedGroqKey => Unprotect(data.GroqKeyProtected);

    public string? EffectiveGeminiKey => FirstNonEmpty(SavedGeminiKey, Environment.GetEnvironmentVariable("SAFETYPER_GEMINI_API_KEY"));
    public string? EffectiveGroqKey => FirstNonEmpty(SavedGroqKey, Environment.GetEnvironmentVariable("SAFETYPER_GROQ_API_KEY"));

    public string GeminiKeySource => !string.IsNullOrWhiteSpace(SavedGeminiKey) ? "Saved securely in app"
        : !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SAFETYPER_GEMINI_API_KEY")) ? "Environment variable"
        : "Not configured";

    public string GroqKeySource => !string.IsNullOrWhiteSpace(SavedGroqKey) ? "Saved securely in app"
        : !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SAFETYPER_GROQ_API_KEY")) ? "Environment variable"
        : "Not configured";

    public void SaveLocal(string url, string model)
    {
        var normalizedUrl = NormalizeLocalUrl(url);
        var normalizedModel = string.IsNullOrWhiteSpace(model) ? DefaultLocalModel : model.Trim();
        Save(data with { LocalUrl = normalizedUrl, LocalModel = normalizedModel });
    }

    public void SaveStt(string url, string model, string pushToTalkKey)
    {
        var normalizedUrl = SttClient.NormalizeUrl(url);
        var normalizedModel = string.IsNullOrWhiteSpace(model) ? SttClient.DefaultSttModel : model.Trim();
        var key = string.IsNullOrWhiteSpace(pushToTalkKey) ? "RightAlt" : pushToTalkKey.Trim();
        Save(data with { SttUrl = normalizedUrl, SttModel = normalizedModel, PushToTalkKey = key });
    }

    public void SaveGeminiKey(string? key) =>
        Save(data with { GeminiKeyProtected = Protect(key?.Trim()) });

    public void SaveGroqKey(string? key) =>
        Save(data with { GroqKeyProtected = Protect(key?.Trim()) });

    public static string NormalizeLocalUrl(string? url)
    {
        var trimmed = url?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            return DefaultLocalUrl;
        if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            return trimmed + "/chat/completions";
        if (trimmed.EndsWith("/v1/", StringComparison.OrdinalIgnoreCase))
            return trimmed + "chat/completions";
        return trimmed;
    }

    private void Save(StoredSettings next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
        File.Move(temporary, path, overwrite: true);
        data = next;
    }

    private static string? FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first : !string.IsNullOrWhiteSpace(second) ? second : null;

    private static string? Protect(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return null;
        var bytes = Encoding.UTF8.GetBytes(plainText);
        var input = new DataBlob { Size = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        var output = new DataBlob();
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            if (!CryptProtectData(ref input, "Safetyper", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                throw new InvalidOperationException("Could not encrypt API key using Windows DPAPI.");
            var encrypted = new byte[output.Size];
            Marshal.Copy(output.Data, encrypted, 0, output.Size);
            return Convert.ToBase64String(encrypted);
        }
        finally
        {
            if (input.Data != IntPtr.Zero)
                Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero)
                LocalFree(output.Data);
        }
    }

    private static string? Unprotect(string? protectedBase64)
    {
        if (string.IsNullOrWhiteSpace(protectedBase64))
            return null;
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(protectedBase64);
        }
        catch (FormatException)
        {
            return null;
        }

        var input = new DataBlob { Size = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        var output = new DataBlob();
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                return null;
            var decrypted = new byte[output.Size];
            Marshal.Copy(output.Data, decrypted, 0, output.Size);
            return Encoding.UTF8.GetString(decrypted);
        }
        finally
        {
            if (input.Data != IntPtr.Zero)
                Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero)
                LocalFree(output.Data);
        }
    }

    private const uint CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr handle);

    private sealed record StoredSettings
    {
        public string? LocalUrl { get; init; }
        public string? LocalModel { get; init; }
        public string? GeminiKeyProtected { get; init; }
        public string? GroqKeyProtected { get; init; }
        public string? SttUrl { get; init; }
        public string? SttModel { get; init; }
        public string? PushToTalkKey { get; init; }
    }
}

internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Safetyper";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
                key.SetValue(ValueName, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
