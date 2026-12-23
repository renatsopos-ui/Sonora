using System.IO;
using System.IO.Pipes;
using System.Diagnostics;

namespace UI.WPF;

internal sealed class DeckBridge : IDisposable
{
    internal const string PipeName = "Sonora.LiveDSP.Control.v1";
    readonly CancellationTokenSource stop = new();
    readonly Task listener;

    public DeckBridge(Func<bool, Task<byte>> respond, string name = PipeName)
    {
        listener = Task.Run(() => Serve(name, respond, stop.Token));
    }

    static async Task Serve(string name, Func<bool, Task<byte>> respond, CancellationToken stopping)
    {
        byte[] buffer = new byte[1];
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stopping);
                using var request = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                request.CancelAfter(TimeSpan.FromSeconds(10));
                // One byte in, one byte out. Never forward files, command lines or audio.
                if (await pipe.ReadAsync(buffer, request.Token) != 1 || buffer[0] is not (1 or 2)) continue;
                buffer[0] = await respond(buffer[0] == 2).WaitAsync(request.Token);
                await pipe.WriteAsync(buffer, request.Token);
                await pipe.FlushAsync(request.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Trace.TraceWarning(ex.Message);
                await Task.Delay(250);
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        _ = listener.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
