using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Core.Audio;

internal static class ExclusiveCable
{
    internal static AudioClient Open(MMDevice cable, int rate, AutoResetEvent signal, out WaveFormat format)
    {
        if (cable.DataFlow != DataFlow.Render) throw new InvalidOperationException();
        var sessions = cable.AudioSessionManager.Sessions;
        for (int i = 0; i < sessions.Count; ++i)
        {
            using var session = sessions[i];
            // WASAPI can still report our stopped shared session as active after a mode switch.
            if (session.State == AudioSessionState.AudioSessionStateActive && session.GetProcessID != Environment.ProcessId)
                throw new InvalidOperationException("Виртуальный выход уже используется");
        }
        foreach (var candidate in new WaveFormat[] { new(rate, 24, 2), new WaveFormatExtensible(rate, 24, 2),
                     new(rate, 16, 2), new WaveFormatExtensible(rate, 16, 2) })
        {
            long aligned = 0;
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                var client = cable.AudioClient;
                bool ready = false;
                try
                {
                    long period = aligned == 0 ? Math.Max(50000, client.MinimumDevicePeriod) : aligned;
                    client.Initialize(AudioClientShareMode.Exclusive, AudioClientStreamFlags.EventCallback,
                        period, period, candidate, Guid.Empty);
                    client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
                    format = candidate;
                    ready = true;
                    return client;
                }
                catch (COMException e) when (e.HResult == unchecked((int)0x88890019) && attempt == 0)
                {
                    aligned = (long)Math.Round(10000000d * client.BufferSize / rate);
                }
                catch (COMException e) when (e.HResult == unchecked((int)0x88890008)) { break; }
                finally { if (!ready) client.Dispose(); }
            }
        }
        throw new NotSupportedException("Нет стереоформата PCM для виртуального кабеля");
    }

    internal static void Fill(Span<byte> dest, int bits, float[] queue, ref int head, ref int count)
    {
        int bytes = bits / 8;
        int scale = 1 << (bits - 1);
        int used = Math.Min(count, dest.Length / (bytes * 2));
        int pos = 0;
        for (int i = 0; i < used; ++i)
        {
            int value = (int)MathF.Round(Math.Clamp(queue[head], -1, 1) * (scale - 1));
            if (++head == queue.Length) head = 0;
            for (int c = 0; c < 2; ++c)
            {
                dest[pos++] = (byte)value;
                dest[pos++] = (byte)(value >> 8);
                if (bytes == 3) dest[pos++] = (byte)(value >> 16);
            }
        }
        count -= used;
        dest[pos..].Clear();
    }
}
