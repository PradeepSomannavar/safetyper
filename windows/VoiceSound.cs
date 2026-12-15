using System.IO;
using System.Runtime.InteropServices;

namespace Safetyper.Windows;

internal static class VoiceSound
{
    private const int SampleRate = 44_100;
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;

    private static readonly byte[] StartWav = BuildStartSound();
    private static readonly byte[] StopWav = BuildStopSound();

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

    // Modern tactile micro-click + airy crystalline major-9th harmonic bloom (C6 -> G6 -> D7)
    private static byte[] BuildStartSound()
    {
        const double totalSec = 0.24;
        var count = (int)(SampleRate * totalSec);
        var mix = new double[count];

        // 1. Subtle precision switch transient (soft pitch-drop pulse, 16ms)
        AddPitchDropPulse(mix, startSec: 0.0, durSec: 0.016, startHz: 240, endHz: 95, gain: 0.22);

        // 2. Staggered crystalline harmonic shimmer (velvety detuned sine + soft octave sparkle)
        AddGlassTone(mix, startSec: 0.008, durSec: 0.170, freqHz: 523.25, gain: 0.20, detuneHz: 1.4);  // C5 warmth
        AddGlassTone(mix, startSec: 0.022, durSec: 0.165, freqHz: 783.99, gain: 0.18, detuneHz: 1.8);  // G5 fifth
        AddGlassTone(mix, startSec: 0.040, durSec: 0.175, freqHz: 1174.66, gain: 0.16, detuneHz: 2.2); // D6 airy 9th
        AddGlassTone(mix, startSec: 0.055, durSec: 0.145, freqHz: 1567.98, gain: 0.08, detuneHz: 2.5); // G6 subtle shimmer

        return EncodeWav(mix);
    }

    // Sleek magnetic snap-down confirmation (G5 -> C5 + soft low thump)
    private static byte[] BuildStopSound()
    {
        const double totalSec = 0.17;
        var count = (int)(SampleRate * totalSec);
        var mix = new double[count];

        AddGlassTone(mix, startSec: 0.000, durSec: 0.085, freqHz: 783.99, gain: 0.16, detuneHz: 1.2); // G5
        AddGlassTone(mix, startSec: 0.032, durSec: 0.115, freqHz: 523.25, gain: 0.19, detuneHz: 1.0); // C5
        AddPitchDropPulse(mix, startSec: 0.030, durSec: 0.022, startHz: 165, endHz: 72, gain: 0.18);

        return EncodeWav(mix);
    }

    private static void AddPitchDropPulse(double[] mix, double startSec, double durSec,
        double startHz, double endHz, double gain)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = (int)(durSec * SampleRate);
        double phase = 0;

        for (var i = 0; i < len && startIdx + i < mix.Length; i++)
        {
            var p = (double)i / len;
            var freq = startHz + (endHz - startHz) * p;
            phase += 2.0 * Math.PI * freq / SampleRate;
            var env = Math.Sin(Math.PI * p) * Math.Exp(-2.2 * p);
            mix[startIdx + i] += Math.Sin(phase) * env * gain;
        }
    }

    private static void AddGlassTone(double[] mix, double startSec, double durSec,
        double freqHz, double gain, double detuneHz)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = (int)(durSec * SampleRate);
        var attack = Math.Max(1, (int)(0.008 * SampleRate));

        for (var i = 0; i < len && startIdx + i < mix.Length; i++)
        {
            var t = (double)i / SampleRate;
            var env = i < attack
                ? (double)i / attack
                : Math.Exp(-6.2 * (t - 0.008) / durSec);

            // Slight dual-oscillator chorus + gentle 2nd harmonic for a lush modern chime
            var primary = Math.Sin(2.0 * Math.PI * freqHz * t);
            var chorus = Math.Sin(2.0 * Math.PI * (freqHz + detuneHz) * t);
            var overtone = Math.Sin(2.0 * Math.PI * (freqHz * 2.0) * t) * Math.Exp(-10.0 * t / durSec);

            var sample = (primary * 0.56 + chorus * 0.30 + overtone * 0.14) * env * gain;
            mix[startIdx + i] += sample;
        }
    }

    private static byte[] EncodeWav(double[] mix)
    {
        var pcm = new byte[mix.Length * 2];
        for (var i = 0; i < mix.Length; i++)
        {
            // Soft tanh limiter to prevent any digital clipping
            var shaped = Math.Tanh(mix[i] * 1.15);
            var s = (short)(Math.Clamp(shaped, -0.96, 0.96) * short.MaxValue);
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
