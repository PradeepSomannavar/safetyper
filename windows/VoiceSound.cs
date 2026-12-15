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

    // "Liquid Glass Activation": subtle air-valve transient + upward resonant liquid glide + FM crystal ping
    private static byte[] BuildStartSound()
    {
        const double totalSec = 0.25;
        var count = (int)(SampleRate * totalSec);
        var mix = new double[count];

        // 1. Soft airy transient (precision shutter/valve breath, 22ms)
        AddAirPuff(mix, startSec: 0.000, durSec: 0.022, gain: 0.09, seed: 42);

        // 2. Smooth upward liquid-bubble resonant glide (310 Hz -> 980 Hz, 46ms)
        AddPitchGlide(mix, startSec: 0.004, durSec: 0.046, startHz: 310, endHz: 980, gain: 0.26);

        // 3. FM crystal-kalimba shimmer ping (carrier 1174.66 Hz D6, 3:1 harmonic modulator)
        AddFmCrystalPing(mix, startSec: 0.036, durSec: 0.195, carrierHz: 1174.66, modRatio: 3.0, modIndex: 1.55, gain: 0.22);

        // 4. Warm harmonic body an octave below (587.33 Hz D5) + airy fifth sparkle (1760 Hz A6)
        AddFmCrystalPing(mix, startSec: 0.042, durSec: 0.165, carrierHz: 587.33, modRatio: 2.0, modIndex: 0.45, gain: 0.16);
        AddFmCrystalPing(mix, startSec: 0.062, durSec: 0.145, carrierHz: 1760.00, modRatio: 2.0, modIndex: 0.35, gain: 0.08);

        return EncodeWav(mix);
    }

    // "Magnetic Seal": silky downward liquid glide + muted woody-glass FM tap
    private static byte[] BuildStopSound()
    {
        const double totalSec = 0.17;
        var count = (int)(SampleRate * totalSec);
        var mix = new double[count];

        AddPitchGlide(mix, startSec: 0.000, durSec: 0.050, startHz: 860, endHz: 270, gain: 0.24);
        AddFmCrystalPing(mix, startSec: 0.022, durSec: 0.115, carrierHz: 587.33, modRatio: 2.0, modIndex: 0.70, gain: 0.17);
        AddAirPuff(mix, startSec: 0.028, durSec: 0.015, gain: 0.06, seed: 99);

        return EncodeWav(mix);
    }

    private static void AddPitchGlide(double[] mix, double startSec, double durSec,
        double startHz, double endHz, double gain)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = (int)(durSec * SampleRate);
        double phase = 0;

        for (var i = 0; i < len && startIdx + i < mix.Length; i++)
        {
            var p = (double)i / len;
            // Exponential frequency sweep sounds natural and liquid to human ears
            var freq = startHz * Math.Pow(endHz / startHz, p);
            phase += 2.0 * Math.PI * freq / SampleRate;
            var env = Math.Sin(Math.PI * p) * Math.Exp(-1.3 * p);
            var wave = Math.Sin(phase) * 0.82 + Math.Sin(phase * 2.0) * 0.18;
            mix[startIdx + i] += wave * env * gain;
        }
    }

    private static void AddFmCrystalPing(double[] mix, double startSec, double durSec,
        double carrierHz, double modRatio, double modIndex, double gain)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = (int)(durSec * SampleRate);
        var attack = Math.Max(1, (int)(0.004 * SampleRate));

        for (var i = 0; i < len && startIdx + i < mix.Length; i++)
        {
            var t = (double)i / SampleRate;
            var env = i < attack
                ? (double)i / attack
                : Math.Exp(-7.0 * (t - 0.004) / durSec);

            // Fast-decaying modulation index gives a crisp metallic-glass attack that settles into pure silk
            var index = modIndex * Math.Exp(-24.0 * t);
            var mod = Math.Sin(2.0 * Math.PI * (carrierHz * modRatio) * t) * index;
            var sample = Math.Sin(2.0 * Math.PI * carrierHz * t + mod);
            mix[startIdx + i] += sample * env * gain;
        }
    }

    private static void AddAirPuff(double[] mix, double startSec, double durSec, double gain, int seed)
    {
        var rng = new Random(seed);
        var startIdx = (int)(startSec * SampleRate);
        var len = (int)(durSec * SampleRate);
        double lp = 0;
        double prev = 0;

        for (var i = 0; i < len && startIdx + i < mix.Length; i++)
        {
            var p = (double)i / len;
            var white = rng.NextDouble() * 2.0 - 1.0;
            // Simple band-shaped soft air filter (high-pass + low-pass)
            var hp = white - prev * 0.85;
            prev = white;
            lp += (hp - lp) * 0.22;
            var env = Math.Sin(Math.PI * p) * Math.Exp(-2.5 * p);
            mix[startIdx + i] += lp * env * gain;
        }
    }

    private static byte[] EncodeWav(double[] mix)
    {
        var pcm = new byte[mix.Length * 2];
        for (var i = 0; i < mix.Length; i++)
        {
            var shaped = Math.Tanh(mix[i] * 1.25);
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
