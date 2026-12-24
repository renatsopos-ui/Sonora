using System.Diagnostics;
using System.Runtime.InteropServices;
using Core.Audio;
using Core.Hardware;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Tests;

// Include only this test process. No physical input, system-wide loopback or audio file is used.
internal static class LoopbackTest
{
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct Blob
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public int Size;
        [FieldOffset(16)] public nint Address;
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    sealed class Completion : IActivateAudioInterfaceCompletionHandler
    {
        internal readonly TaskCompletionSource<IAudioClient> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try
            {
                op.GetActivateResult(out int hr, out object instance);
                Marshal.ThrowExceptionForHR(hr);
                Result.TrySetResult((IAudioClient)instance);
            }
            catch (Exception ex) { Result.TrySetException(ex); }
        }
    }

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int ActivateAudioInterfaceAsync(string device, in Guid iid, in Blob parameters,
        IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation operation);

    static unsafe AudioClient Open()
    {
        // VT_BLOB with AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK and INCLUDE_TARGET_PROCESS_TREE.
        int* model = stackalloc int[] { 1, Environment.ProcessId, 0 };
        var blob = new Blob { Type = 65, Size = 12, Address = (nint)model };
        var completion = new Completion();
        Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", typeof(IAudioClient).GUID,
            blob, completion, out var operation));
        try { return new AudioClient(completion.Result.Task.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult()); }
        finally { Marshal.ReleaseComObject(operation); GC.KeepAlive(completion); }
    }

    internal static void Verify()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) throw new PlatformNotSupportedException();
        var cable = Devices.Scan(false).Bridges.First(Devices.IsCableInput);
        using var devices = new MMDeviceEnumerator();
        int Count(bool isolated)
        {
            using var capture = Open();
            capture.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.Loopback |
                AudioClientStreamFlags.AutoConvertPcm, 1000000, 0, new WaveFormat(44100, 16, 2), Guid.Empty);
            var reader = capture.AudioCaptureClient;
            // Windows supplies packets even for missing streams. A tiny constant offset identifies
            // this process in the virtual cable without a tone, microphone input or a physical output.
            var marker = new float[960];
            Array.Fill(marker, 4f / 32768);
            capture.Start();
            int packets = 0, frames = 0;
            try
            {
                using var sink = new LiveEngine.Sink(devices, cable.Id, 48000, isolated);
                sink.Queue(marker);
                sink.Drain();
                var time = Stopwatch.StartNew();
                while (time.ElapsedMilliseconds < 700)
                {
                    if (!sink.Signal.WaitOne(1500)) throw new TimeoutException("Cable render events");
                    sink.Queue(marker);
                    sink.Drain(true);
                    while (reader.GetNextPacketSize() > 0)
                    {
                        var data = reader.GetBuffer(out int count, out var flags);
                        try
                        {
                            packets++;
                            if ((flags & AudioClientBufferFlags.Silent) == 0)
                                for (int i = 0; i < count; ++i)
                                    if (Marshal.ReadInt16(data, 4 * i) >= 2) ++frames;
                        }
                        finally { reader.ReleaseBuffer(count); }
                    }
                }
            }
            finally { capture.Stop(); }
            Console.WriteLine($"Process loopback · isolated {isolated} · {packets} packets · {frames} marker frames");
            return frames;
        }
        int exclusive = Count(true);
        Thread.Sleep(150);
        int shared = Count(false);
        Thread.Sleep(150);
        int switched = Count(true);
        if (shared < 1000 || exclusive != 0 || switched != 0) throw new InvalidOperationException("Isolation comparison inconclusive");
    }
}
