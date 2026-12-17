using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace YAPA.Avalonia.Audio.CoreAudio;

/// <summary>
/// One float32 playback stream on macOS, through an AudioQueue: the same blocking contract as
/// <see cref="PulseAudio.PulseSimpleStream"/>, so cues, ticks and the generated ambience play in process
/// with the same low latency instead of a player process per sound.
/// </summary>
/// <remarks>
/// A fixed ring of small buffers: <see cref="Write"/> fills a free one and hands it to the queue, waiting for
/// one to come back when all are queued, so at most the target latency is ever ahead of the speaker
/// (pa_simple_write blocks the same way). The queue pauses itself after a quiet spell, so an idle YAPA
/// doesn't keep the audio device running.
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed unsafe class AudioQueueStream : ICueOutputStream
{
    private const string AudioToolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const uint LinearPcm = 0x6C70636D;                 // 'lpcm'
    private const uint FloatPacked = (1 << 0) | (1 << 3);       // kAudioFormatFlagIsFloat | kAudioFormatFlagIsPacked
    private static readonly TimeSpan BufferLength = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan PauseWhenQuiet = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(2);

    [StructLayout(LayoutKind.Sequential)]
    private struct StreamDescription
    {
        public double SampleRate;
        public uint FormatId;
        public uint FormatFlags;
        public uint BytesPerPacket;
        public uint FramesPerPacket;
        public uint BytesPerFrame;
        public uint ChannelsPerFrame;
        public uint BitsPerChannel;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueueBuffer
    {
        public uint Capacity;
        public IntPtr Data;
        public uint ByteSize;
        public IntPtr UserData;
        public uint PacketDescriptionCapacity;
        public IntPtr PacketDescriptions;
        public uint PacketDescriptionCount;
    }

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueNewOutput(ref StreamDescription format, IntPtr callback, IntPtr userData, IntPtr runLoop, IntPtr runLoopMode, uint flags, out IntPtr queue);
    [DllImport(AudioToolbox)] private static extern int AudioQueueAllocateBuffer(IntPtr queue, uint bytes, out IntPtr buffer);
    [DllImport(AudioToolbox)] private static extern int AudioQueueEnqueueBuffer(IntPtr queue, IntPtr buffer, uint packetDescriptions, IntPtr descriptions);
    [DllImport(AudioToolbox)] private static extern int AudioQueueStart(IntPtr queue, IntPtr startTime);
    [DllImport(AudioToolbox)] private static extern int AudioQueuePause(IntPtr queue);
    [DllImport(AudioToolbox)] private static extern int AudioQueueReset(IntPtr queue);
    [DllImport(AudioToolbox)] private static extern int AudioQueueDispose(IntPtr queue, byte immediate);

    private readonly object _gate = new();
    private readonly int _bufferCount;
    private readonly uint _bufferBytes;
    private readonly ConcurrentQueue<IntPtr> _free = new();
    private readonly SemaphoreSlim _available;
    private readonly Timer _quiet;
    private GCHandle _self;
    private IntPtr _queue;
    private bool _running;
    private int _queued;
    private bool _disposed;

    public int SampleRate { get; }
    public int Channels { get; }

    private AudioQueueStream(int sampleRate, int channels, int bufferCount)
    {
        SampleRate = sampleRate;
        Channels = channels;
        _bufferCount = bufferCount;
        _bufferBytes = (uint)(Math.Max(1, (int)(sampleRate * BufferLength.TotalSeconds)) * channels * sizeof(float));
        _available = new SemaphoreSlim(0, bufferCount);
        _quiet = new Timer(_ => PauseIfQuiet(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <param name="targetLatency">How much audio may be queued ahead: the ring holds that much, in 10 ms buffers.</param>
    public static AudioQueueStream? TryOpen(int sampleRate, int channels, TimeSpan targetLatency, out string error)
    {
        try
        {
            var count = Math.Clamp((int)Math.Ceiling(targetLatency / BufferLength), 3, 64);
            var stream = new AudioQueueStream(sampleRate, channels, count);
            if (!stream.Create(out error))
            {
                stream.Dispose();
                return null;
            }
            return stream;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            error = ex.Message;
            return null;
        }
    }

    private bool Create(out string error)
    {
        var format = new StreamDescription
        {
            SampleRate = SampleRate,
            FormatId = LinearPcm,
            FormatFlags = FloatPacked,
            BytesPerPacket = (uint)(Channels * sizeof(float)),
            FramesPerPacket = 1,
            BytesPerFrame = (uint)(Channels * sizeof(float)),
            ChannelsPerFrame = (uint)Channels,
            BitsPerChannel = 32,
        };
        if (!_self.IsAllocated) _self = GCHandle.Alloc(this);
        // No run loop: the queue calls back on its own thread.
        var status = AudioQueueNewOutput(ref format, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnBufferDone,
            GCHandle.ToIntPtr(_self), IntPtr.Zero, IntPtr.Zero, 0, out _queue);
        if (status != 0)
        {
            error = $"AudioQueueNewOutput failed ({status})";
            _queue = IntPtr.Zero;
            return false;
        }
        for (var i = 0; i < _bufferCount; i++)
        {
            status = AudioQueueAllocateBuffer(_queue, _bufferBytes, out var buffer);
            if (status != 0)
            {
                error = $"AudioQueueAllocateBuffer failed ({status})";
                return false;
            }
            _free.Enqueue(buffer);
            _available.Release();
        }
        error = "";
        return true;
    }

    public bool Write(ReadOnlySpan<float> interleaved, out string error)
    {
        var bytes = MemoryMarshal.AsBytes(interleaved);
        while (!bytes.IsEmpty)
        {
            if (!_available.Wait(Stalled))
            {
                error = "the audio device stopped taking samples";
                return false;
            }
            lock (_gate)
            {
                if (_disposed || _queue == IntPtr.Zero || !_free.TryDequeue(out var buffer))
                {
                    error = "stream closed";
                    return false;
                }
                var b = (QueueBuffer*)buffer;
                var n = (int)Math.Min(b->Capacity, (uint)bytes.Length);
                bytes[..n].CopyTo(new Span<byte>((void*)b->Data, n));
                b->ByteSize = (uint)n;
                var status = AudioQueueEnqueueBuffer(_queue, buffer, 0, IntPtr.Zero);
                if (status != 0)
                {
                    _free.Enqueue(buffer);
                    _available.Release();
                    error = $"AudioQueueEnqueueBuffer failed ({status})";
                    return false;
                }
                Interlocked.Increment(ref _queued);
                if (!_running)
                {
                    status = AudioQueueStart(_queue, IntPtr.Zero);
                    if (status != 0)
                    {
                        error = $"AudioQueueStart failed ({status})";
                        return false;
                    }
                    _running = true;
                }
                _quiet.Change(PauseWhenQuiet, Timeout.InfiniteTimeSpan);
                bytes = bytes[n..];
            }
        }
        error = "";
        return true;
    }

    /// <summary>Drops what's queued but not heard: a superseded cue stops at once.</summary>
    public bool Flush()
    {
        lock (_gate)
        {
            if (_queue == IntPtr.Zero) return false;
            // Reset hands every queued buffer back through the callback.
            if (AudioQueueReset(_queue) != 0) return false;
        }
        return WaitForAll(TimeSpan.FromMilliseconds(250)) || Rebuild();
    }

    public bool Drain()
    {
        var queued = Volatile.Read(ref _queued);
        return WaitForAll(BufferLength * (queued + 1) + TimeSpan.FromMilliseconds(500));
    }

    public TimeSpan? Latency
    {
        get
        {
            // What's queued, plus the device's own output buffer (a few milliseconds on built-in output).
            var queued = Volatile.Read(ref _queued);
            return BufferLength * queued + TimeSpan.FromMilliseconds(5);
        }
    }

    private bool WaitForAll(TimeSpan timeout)
    {
        var until = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Volatile.Read(ref _queued) > 0)
        {
            if (Environment.TickCount64 > until) return false;
            Thread.Sleep(2);
        }
        return true;
    }

    /// <summary>A queue that won't give its buffers back is replaced whole.</summary>
    private bool Rebuild()
    {
        lock (_gate)
        {
            if (_queue != IntPtr.Zero) AudioQueueDispose(_queue, 1);
            _queue = IntPtr.Zero;
            _running = false;
            while (_free.TryDequeue(out _)) { }
            while (_available.CurrentCount > 0) _available.Wait(0);
            Volatile.Write(ref _queued, 0);
            return Create(out _);
        }
    }

    private void PauseIfQuiet()
    {
        lock (_gate)
        {
            if (_disposed || !_running || Volatile.Read(ref _queued) > 0) return;
            AudioQueuePause(_queue);
            _running = false;
        }
    }

    private void Returned(IntPtr buffer)
    {
        Interlocked.Decrement(ref _queued);
        _free.Enqueue(buffer);
        _available.Release();
    }

    [UnmanagedCallersOnly]
    private static void OnBufferDone(IntPtr userData, IntPtr queue, IntPtr buffer)
    {
        if (GCHandle.FromIntPtr(userData).Target is AudioQueueStream stream) stream.Returned(buffer);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _quiet.Dispose();
            // Immediate disposal is synchronous: no callback runs after it returns.
            if (_queue != IntPtr.Zero) AudioQueueDispose(_queue, 1);
            _queue = IntPtr.Zero;
        }
        if (_self.IsAllocated) _self.Free();
        _available.Dispose();
    }
}
