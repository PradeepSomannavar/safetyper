using System.IO;
using System.Runtime.InteropServices;

namespace Safetyper.Windows;

internal static class VoiceSound
{
    private const int SampleRate = 44_100;
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;

    private static readonly byte[] StartWav = BuildChime(
        (587.33, 0.000, 0.065, 0.24),   // D5 warm soft attack
        (880.00, 0.045, 0.095, 0.26));  // A5 crisp ascending lift

    private static readonly byte[] StopWav = BuildChime(
        (783.99, 0.000, 0.055, 0.20),   // G5
        (523.25, 0.038, 0.080, 0.18));  // C5 gentle descending confirm

    private static readonly GCHandle StartPin = GCHandle.Alloc(StartWav, GCHandleType.Pinned);
    private static readonly GCHandle StopPin = GCHandle.Alloc(StopWav, GCHandleType.Pinned);

    public static void PlayStart()
    {
        try { PlaySound(StartPin.AddrOfPinnedObject(), IntPtr.Zero, SndMemory | SndAsync | SndNoDefault); }
        catch { /* ignore audio device errors */ }
    }

    public static void PlayStop()
    {
        try { PlaySound(StopPin.AddrOfPinnedObject(), IntPtr.Zero, SndMemory | SndAsync | SndNoDefault); }
        catch { /* ignore audio device errors */ }
    }

    private static byte[] BuildChime(params (double FreqHz, double StartSec, double DurationSec, double Gain)[] notes)
    {
        var totalSec = notes.Max(n => n.StartSec + n.DurationSec) + 0.02;
        var sampleCount = (int)(SampleRate * totalSec);
        var mix = new double[sampleCount];

        foreach (var (freq, startSec, durSec, gain) in notes)
        {
            var startIdx = (int)(startSec * SampleRate);
            var len = (int)(durSec * SampleRate);
            var attack = Math.Max(1, (int)(0.006 * SampleRate)); // 6ms click-free fade-in

            for (var i = 0; i < len && startIdx + i < sampleCount; i++)
            {
                var t = (double)i / SampleRate;
                var env = i < attack
                    ? (double)i / attack
                    : Math.Exp(-5.5 * (t - 0.006) / durSec);
                // Fundamental + subtle second harmonic for a tactile glassy tone
                var wave = Math.Sin(2.0 * Math.PI * freq * t) * 0.85
                         + Math.Sin(2.0 * Math.PI * (freq * 2.0) * t) * 0.15;
                mix[startIdx + i] += wave * env * gain;
            }
        }

        var pcm = new byte[sampleCount * 2];
        for (var i = 0; i < sampleCount; i++)
        {
            var clamped = Math.Clamp(mix[i], -0.95, 0.95);
            var s = (short)(clamped * short.MaxValue);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        using var ms = new MemoryStream(44 + pcm.Length);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + pcm.Length);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(pcm.Length);
        bw.Write(pcm);
        return ms.ToArray();
    }

    [DllImport("winmm.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);
}
