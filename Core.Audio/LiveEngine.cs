using System.Runtime.InteropServices;
using Core.Audio.DSP;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Core.Audio;

public sealed record Routing(string Input, string? Bridge, string? Monitor, int Rate, bool Exclusive,
    bool IsolateBridge = false);

public sealed class LiveEngine : IDisposable
{
    readonly ManualResetEvent stop = new(false);
    readonly Thread worker;
    readonly Routing route;
    readonly LiveProcessor processor;
    readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int disposed;
    public volatile bool Muted;
    public volatile float InputPeak, OutputPeak;
    public volatile Exception? Failure;
    public Analyzer Analyzer { get; } = new();
    public string Format { get; private set; } = "";
    public Task Ready => started.Task;
    public void Update(Profile profile, bool transition = false) => processor.Update(profile, transition);

    public LiveEngine(Routing routing, Profile p, IEffects? plugins, bool muted = false)
    {
        if (routing.Rate != p.Rate || routing.Monitor != null && routing.Monitor == routing.Bridge)
            throw new ArgumentException("Проверьте частоту и устройства вывода");
        route = routing;
        Muted = muted;
        processor = new LiveProcessor(p, plugins);
        worker = new Thread(Run) { IsBackground = true, Name = "Sonora WASAPI", Priority = ThreadPriority.AboveNormal };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
    static extern nint AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);
    [DllImport("avrt.dll")]
    static extern bool AvRevertMmThreadCharacteristics(nint handle);

    void Run()
    {
        uint index = 0;
        nint priority = AvSetMmThreadCharacteristics("Pro Audio", ref index);
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var input = devices.GetDevice(route.Input);
            using var captureEvent = new AutoResetEvent(false);
            var mode = route.Exclusive ? AudioClientShareMode.Exclusive : AudioClientShareMode.Shared;
            using var client = Prepare(input, route.Rate, mode, captureEvent, out var format);
            using var bridge = route.Bridge == null ? null : new Sink(devices, route.Bridge, route.Rate, route.IsolateBridge);
            using var monitor = route.Monitor == null ? null : new Sink(devices, route.Monitor, route.Rate);
            List<WaitHandle> events = [stop, captureEvent];
            if (bridge != null) events.Add(bridge.Signal);
            if (monitor != null) events.Add(monitor.Signal);
            WaitHandle[] handles = events.ToArray();
            float[] scratch = new float[Math.Max(4096, client.BufferSize)];
            var capture = client.AudioCaptureClient;
            Format = $"{route.Rate} Hz · PCM24 · {mode} · {client.BufferSize} frames";
            if (bridge != null && route.IsolateBridge) Format += " · кабель Exclusive";
            client.Start();
            try
            {
                started.TrySetResult();
                while (true)
                {
                    int signal = WaitHandle.WaitAny(handles, 2500);
                    if (signal == 0) break;
                    if (signal == WaitHandle.WaitTimeout) throw new TimeoutException("WASAPI не отвечает");
                    // Exclusive capture signals one complete buffer. Packet queries are shared-only.
                    while (!stop.WaitOne(0) && (route.Exclusive ? signal == 1 : capture.GetNextPacketSize() > 0))
                    {
                        nint address = capture.GetBuffer(out int count, out var state);
                        if (count == 0) break;
                        try
                        {
                            var block = scratch.AsSpan(0, count);
                            if ((state & AudioClientBufferFlags.Silent) != 0) block.Clear();
                            else Decode(address, format.Channels, block);
                            float peak = 0;
                            foreach (float sample in block) peak = Math.Max(peak, Math.Abs(sample));
                            InputPeak = peak;
                            processor.Process(block);
                            if (Muted) block.Clear();
                            OutputPeak = Muted ? 0 : processor.Peak;
                            Analyzer.Push(block);
                            bridge?.Queue(block);
                            monitor?.Queue(block);
                        }
                        finally { capture.ReleaseBuffer(count); }
                        if (route.Exclusive) break;
                    }
                    bridge?.Drain(signal == 2);
                    monitor?.Drain();
                }
            }
            finally { client.Stop(); }
        }
        catch (Exception ex) { Failure = ex; started.TrySetException(ex); }
        finally { if (priority != 0) AvRevertMmThreadCharacteristics(priority); }
    }

    public static string Probe(string input, string? output, int rate)
    {
        using var e = new MMDeviceEnumerator();
        using var device = e.GetDevice(input);
        using var signal = new AutoResetEvent(false);
        using var client = Prepare(device, rate, AudioClientShareMode.Shared, signal, out var format);
        using var sink = output == null ? null : new Sink(e, output, rate);
        return $"{format} · {client.BufferSize} frames";
    }

    static AudioClient Prepare(MMDevice input, int rate, AudioClientShareMode mode, AutoResetEvent signal, out WaveFormat format)
    {
        bool exclusive = mode == AudioClientShareMode.Exclusive;
        var flags = AudioClientStreamFlags.EventCallback;
        if (!exclusive) flags |= AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality;
        WaveFormat[] candidates = [new(rate, 24, 1), new(rate, 24, 2), new WaveFormatExtensible(rate, 24, 1), new WaveFormatExtensible(rate, 24, 2)];
        foreach (var candidate in candidates)
        {
            long aligned = 0;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var client = input.AudioClient;
                bool initialized = false;
                try
                {
                    long duration = exclusive ? (aligned == 0 ? Math.Max(30000, client.MinimumDevicePeriod) : aligned) : 0;
                    client.Initialize(mode, flags, duration, duration, candidate, Guid.Empty);
                    client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
                    format = candidate;
                    initialized = true;
                    return client;
                }
                catch (COMException ex) when (ex.HResult == unchecked((int)0x88890019) && exclusive && attempt == 0)
                {
                    // AUDCLNT_E_BUFFER_SIZE_NOT_ALIGNED requires a new client and a frame-aligned period.
                    aligned = (long)Math.Round(10000000d * client.BufferSize / rate);
                }
                catch (COMException ex) when (ex.HResult == unchecked((int)0x88890008)) { break; }
                finally { if (!initialized) client.Dispose(); }
            }
        }
        throw new NotSupportedException($"Нет {mode} PCM24 · {rate} Hz. Выберите другой режим или частоту.");
    }

    static unsafe void Decode(nint address, int channels, Span<float> block)
    {
        byte* data = (byte*)address;
        for (int i = 0; i < block.Length; i++)
        {
            int sum = 0;
            for (int j = 0; j < channels; j++, data += 3)
                sum += data[0] | data[1] << 8 | (sbyte)data[2] << 16;
            block[i] = sum / (8388608f * channels);
        }
    }

    internal sealed class Sink : IDisposable
    {
        readonly MMDevice device;
        readonly AudioClient client;
        readonly AudioRenderClient writer;
        readonly WaveFormat? direct;
        readonly float[] queue;
        int head, count;
        bool playing;
        public AutoResetEvent Signal { get; } = new(false);
        public Sink(MMDeviceEnumerator devices, string id, int rate, bool isolate = false)
        {
            try
            {
                device = devices.GetDevice(id);
                if (isolate)
                {
                    try { client = ExclusiveCable.Open(device, rate, Signal, out direct); }
                    catch (Exception e) when (e is COMException or InvalidOperationException or NotSupportedException)
                    {
                        throw new InvalidOperationException("Кабель занят или не поддерживает Exclusive. Закройте другие программы вывода в кабель или отключите изоляцию в настройках.", e);
                    }
                }
                else
                {
                    client = device.AudioClient;
                    client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback |
                        AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality |
                        AudioClientStreamFlags.NoPersist, 0, 0, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2), Guid.Empty);
                    client.SetEventHandle(Signal.SafeWaitHandle.DangerousGetHandle());
                    client.AudioStreamVolume.SetAllVolumes([1f, 1f]);
                }
                writer = client.AudioRenderClient;
                queue = new float[Math.Max(rate / 50, client.BufferSize * 3)];
            }
            catch { Dispose(); throw; }
        }
        public void Queue(ReadOnlySpan<float> block)
        {
            foreach (float sample in block)
            {
                if (count == queue.Length) { head = (head + 1) % queue.Length; count--; }
                queue[(head + count++) % queue.Length] = sample;
            }
        }
        public unsafe void Drain(bool signaled = false)
        {
            // Event-driven exclusive render consumes a complete buffer on every wakeup.
            if (direct != null && (playing ? !signaled : count < 2 * client.BufferSize)) return;
            if (direct == null && count == 0) return;
            int frames = direct != null ? client.BufferSize : Math.Min(count, client.BufferSize - client.CurrentPadding);
            if (frames <= 0) return;
            var address = writer.GetBuffer(frames);
            try
            {
                if (direct != null)
                {
                    var pcm = new Span<byte>((void*)address, frames * direct.BlockAlign);
                    ExclusiveCable.Fill(pcm, direct.BitsPerSample, queue, ref head, ref count);
                }
                else
                {
                    float* output = (float*)address;
                    for (int i = 0; i < frames; i++)
                    {
                        output[2 * i] = output[2 * i + 1] = queue[head++];
                        if (head == queue.Length) head = 0;
                    }
                    count -= frames;
                }
            }
            finally { writer.ReleaseBuffer(frames, AudioClientBufferFlags.None); }
            if (!playing) { client.Start(); playing = true; }
        }
        public void Dispose()
        {
            try { if (playing) client.Stop(); }
            finally { client?.Dispose(); device?.Dispose(); Signal.Dispose(); }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Set();
        worker.Join();
        stop.Dispose();
    }
}
