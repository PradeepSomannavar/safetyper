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

    private readonly object lifecycleSync = new();
    private readonly object pcmSync = new();
    private readonly object winmmSync = new();
    private readonly WaveInProc callback;
    private IntPtr handle;
    private BufferSlot[] slots = [];
    private MemoryStream? pcm;
    private volatile bool recording;
    private int activeCallbacks;

    public event Action<float>? LevelChanged;

    public VoiceRecorder()
    {
        callback = OnWaveIn;
    }

    public bool IsRecording => recording;

    public bool Start(out string? error)
    {
        error = null;
        lock (lifecycleSync)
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

            var openResult = WaveInOpen(out var openedHandle, WaveMapper, ref format, callback, IntPtr.Zero, CallbackFunction);
            if (openResult != 0)
            {
                error = $"Could not open microphone (WinMM error {openResult}).";
                return false;
            }

            lock (pcmSync)
                pcm = new MemoryStream(SampleRate * 2 * 10);

            var allocated = new List<BufferSlot>(BufferCount);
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
                WaveInPrepareHeader(openedHandle, headerPtr, (uint)Marshal.SizeOf<WaveHeader>());
                WaveInAddBuffer(openedHandle, headerPtr, (uint)Marshal.SizeOf<WaveHeader>());
                allocated.Add(new BufferSlot(buffer, dataPin, headerPtr));
            }
            slots = [.. allocated];

            lock (winmmSync)
                handle = openedHandle;

            recording = true;
            var startResult = WaveInStart(openedHandle);
            if (startResult != 0)
            {
                error = $"Could not start recording (WinMM error {startResult}).";
                StopInternal();
                return false;
            }
            return true;
        }
    }

    public byte[] StopAndGetWav()
    {
        var rawPcm = StopInternal();
        return rawPcm.Length < 1600 ? [] : WrapAsWav(rawPcm);
    }

    private byte[] StopInternal()
    {
        lock (lifecycleSync)
        {
            recording = false;

            IntPtr h;
            lock (winmmSync)
            {
                h = handle;
                handle = IntPtr.Zero;
            }

            if (h != IntPtr.Zero)
            {
                // Called outside any lock held by OnWaveIn so WinMM's WIM_DATA flush never deadlocks.
                WaveInStop(h);
                WaveInReset(h);
            }

            var waitUntil = Environment.TickCount64 + 250;
            while (Volatile.Read(ref activeCallbacks) > 0 && Environment.TickCount64 < waitUntil)
                Thread.Sleep(5);

            var currentSlots = slots;
            slots = [];

            if (h != IntPtr.Zero)
            {
                foreach (var slot in currentSlots)
                    WaveInUnprepareHeader(h, slot.HeaderPtr, (uint)Marshal.SizeOf<WaveHeader>());
                WaveInClose(h);
            }

            foreach (var slot in currentSlots)
            {
                if (slot.DataPin.IsAllocated)
                    slot.DataPin.Free();
                if (slot.HeaderPtr != IntPtr.Zero)
                    Marshal.FreeHGlobal(slot.HeaderPtr);
            }

            byte[] rawPcm;
            lock (pcmSync)
            {
                rawPcm = pcm?.ToArray() ?? [];
                pcm?.Dispose();
                pcm = null;
            }
            return rawPcm;
        }
    }

    private void OnWaveIn(IntPtr hwi, uint msg, IntPtr instance, IntPtr param1, IntPtr param2)
    {
        if (msg != WimData || !recording)
            return;

        Interlocked.Increment(ref activeCallbacks);
        try
        {
            if (!recording)
                return;

            var header = Marshal.PtrToStructure<WaveHeader>(param1);
            var recorded = (int)header.BytesRecorded;
            float level = 0;

            if (recorded > 0)
            {
                var currentSlots = slots;
                BufferSlot? slot = null;
                for (var i = 0; i < currentSlots.Length; i++)
                {
                    if (currentSlots[i].HeaderPtr == param1)
                    {
                        slot = currentSlots[i];
                        break;
                    }
                }
                if (slot is not null)
                {
                    var count = Math.Min(recorded, slot.Buffer.Length);
                    lock (pcmSync)
                        pcm?.Write(slot.Buffer, 0, count);
                    level = ComputeRms(slot.Buffer, count);
                }
            }

            // Never call waveInAddBuffer directly inside waveInProc (WinMM deadlock hazard).
            if (recording)
                ThreadPool.QueueUserWorkItem(_ => RequeueBuffer(hwi, param1));

            if (level > 0 && recording)
            {
                try { LevelChanged?.Invoke(level); }
                catch { /* ignore UI shutdown races */ }
            }
        }
        finally
        {
            Interlocked.Decrement(ref activeCallbacks);
        }
    }

    private void RequeueBuffer(IntPtr hwi, IntPtr headerPtr)
    {
        lock (winmmSync)
        {
            if (recording && handle == hwi && handle != IntPtr.Zero)
                WaveInAddBuffer(handle, headerPtr, (uint)Marshal.SizeOf<WaveHeader>());
        }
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

    public void Dispose() => StopInternal();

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
