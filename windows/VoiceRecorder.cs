using System.IO;
using System.Runtime.InteropServices;

namespace Safetyper.Windows;

internal sealed class VoiceRecorder : IDisposable
{
    private const int SampleRate = 16_000;
    private const int BitsPerSample = 16;
    private const int Channels = 1;
    private const int BufferCount = 4;
    private const int BufferMs = 100;
    private const int BufferBytes = SampleRate * (BitsPerSample / 8) * Channels * BufferMs / 1000;

    private readonly object sync = new();
    private readonly WaveInProc callback;
    private IntPtr handle;
    private readonly List<BufferSlot> slots = [];
    private MemoryStream? pcm;
    private bool recording;

    public event Action<float>? LevelChanged;

    public VoiceRecorder()
    {
        callback = OnWaveIn;
    }

    public bool IsRecording
    {
        get { lock (sync) return recording; }
    }

    public bool Start(out string? error)
    {
        error = null;
        lock (sync)
        {
            if (recording)
                return true;

            var format = new WaveFormatEx
            {
                FormatTag = 1, // PCM
                Channels = Channels,
                SamplesPerSec = SampleRate,
                BitsPerSample = BitsPerSample,
                BlockAlign = (ushort)(Channels * BitsPerSample / 8),
                AvgBytesPerSec = SampleRate * Channels * BitsPerSample / 8,
                ExtraSize = 0,
            };

            var openResult = WaveInOpen(out handle, WaveMapper, ref format, callback, IntPtr.Zero, CallbackFunction);
            if (openResult != 0)
            {
                error = $"Could not open microphone (WinMM error {openResult}).";
                handle = IntPtr.Zero;
                return false;
            }

            pcm = new MemoryStream(SampleRate * 2 * 10);
            slots.Clear();
            for (var i = 0; i < BufferCount; i++)
            {
                var buffer = new byte[BufferBytes];
                var dataPin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                var header = new WaveHeader
                {
                    Data = dataPin.AddrOfPinnedObject(),
                    BufferLength = (uint)buffer.Length,
                };
                var headerPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
                Marshal.StructureToPtr(header, headerPtr, false);
                WaveInPrepareHeader(handle, headerPtr, (uint)Marshal.SizeOf<WaveHeader>());
                WaveInAddBuffer(handle, headerPtr, (uint)Marshal.SizeOf<WaveHeader>());
                slots.Add(new BufferSlot(buffer, dataPin, headerPtr));
            }

            recording = true;
            var startResult = WaveInStart(handle);
            if (startResult != 0)
            {
                error = $"Could not start recording (WinMM error {startResult}).";
                CleanupLocked();
                return false;
            }
            return true;
        }
    }

    public byte[] StopAndGetWav()
    {
        byte[] rawPcm;
        lock (sync)
        {
            if (!recording)
                return [];
            recording = false;
            if (handle != IntPtr.Zero)
            {
                WaveInStop(handle);
                WaveInReset(handle);
            }
            rawPcm = pcm?.ToArray() ?? [];
            CleanupLocked();
        }
        return rawPcm.Length < 1600 ? [] : WrapAsWav(rawPcm);
    }

    private void OnWaveIn(IntPtr hwi, uint msg, IntPtr instance, IntPtr param1, IntPtr param2)
    {
        if (msg != WimData)
            return;

        float level = 0;
        lock (sync)
        {
            if (!recording || handle == IntPtr.Zero || pcm is null)
                return;

            var header = Marshal.PtrToStructure<WaveHeader>(param1);
            var recorded = (int)header.BytesRecorded;
            if (recorded > 0)
            {
                var slot = slots.FirstOrDefault(s => s.HeaderPtr == param1);
                if (slot is not null)
                {
                    pcm.Write(slot.Buffer, 0, Math.Min(recorded, slot.Buffer.Length));
                    level = ComputeRms(slot.Buffer, Math.Min(recorded, slot.Buffer.Length));
                }
            }
            WaveInAddBuffer(handle, param1, (uint)Marshal.SizeOf<WaveHeader>());
        }
        if (level > 0)
            LevelChanged?.Invoke(level);
    }

    private static float ComputeRms(byte[] buffer, int count)
    {
        double sum = 0;
        var samples = count / 2;
        for (var i = 0; i + 1 < count; i += 2)
        {
            short sample = (short)(buffer[i] | (buffer[i + 1] << 8));
            var norm = sample / 32768.0;
            sum += norm * norm;
        }
        return samples == 0 ? 0f : (float)Math.Min(1.0, Math.Sqrt(sum / samples) * 4.5);
    }

    private static byte[] WrapAsWav(byte[] rawPcm)
    {
        using var ms = new MemoryStream(44 + rawPcm.Length);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + rawPcm.Length);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)Channels);
        bw.Write(SampleRate);
        bw.Write(SampleRate * Channels * BitsPerSample / 8);
        bw.Write((short)(Channels * BitsPerSample / 8));
        bw.Write((short)BitsPerSample);
        bw.Write("data"u8);
        bw.Write(rawPcm.Length);
        bw.Write(rawPcm);
        return ms.ToArray();
    }

    private void CleanupLocked()
    {
        if (handle != IntPtr.Zero)
        {
            foreach (var slot in slots)
                WaveInUnprepareHeader(handle, slot.HeaderPtr, (uint)Marshal.SizeOf<WaveHeader>());
            WaveInClose(handle);
            handle = IntPtr.Zero;
        }
        foreach (var slot in slots)
        {
            if (slot.DataPin.IsAllocated)
                slot.DataPin.Free();
            if (slot.HeaderPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(slot.HeaderPtr);
        }
        slots.Clear();
        pcm?.Dispose();
        pcm = null;
    }

    public void Dispose()
    {
        lock (sync)
        {
            recording = false;
            CleanupLocked();
        }
    }

    private sealed record BufferSlot(byte[] Buffer, GCHandle DataPin, IntPtr HeaderPtr);

    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint CallbackFunction = 0x00030000;
    private const uint WimData = 0x3C0;

    private delegate void WaveInProc(IntPtr hwi, uint msg, IntPtr instance, IntPtr param1, IntPtr param2);

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll", EntryPoint = "waveInOpen")]
    private static extern int WaveInOpen(out IntPtr hwi, uint deviceId, ref WaveFormatEx format,
        WaveInProc callback, IntPtr instance, uint flags);

    [DllImport("winmm.dll", EntryPoint = "waveInPrepareHeader")]
    private static extern int WaveInPrepareHeader(IntPtr hwi, IntPtr header, uint size);

    [DllImport("winmm.dll", EntryPoint = "waveInUnprepareHeader")]
    private static extern int WaveInUnprepareHeader(IntPtr hwi, IntPtr header, uint size);

    [DllImport("winmm.dll", EntryPoint = "waveInAddBuffer")]
    private static extern int WaveInAddBuffer(IntPtr hwi, IntPtr header, uint size);

    [DllImport("winmm.dll", EntryPoint = "waveInStart")]
    private static extern int WaveInStart(IntPtr hwi);

    [DllImport("winmm.dll", EntryPoint = "waveInStop")]
    private static extern int WaveInStop(IntPtr hwi);

    [DllImport("winmm.dll", EntryPoint = "waveInReset")]
    private static extern int WaveInReset(IntPtr hwi);

    [DllImport("winmm.dll", EntryPoint = "waveInClose")]
    private static extern int WaveInClose(IntPtr hwi);
}
