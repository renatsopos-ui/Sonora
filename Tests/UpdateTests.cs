using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Audio;
using Core.Hardware;
using NAudio.CoreAudioApi;
using UI.WPF.Updates;
using UI.WPF.ViewModels;

namespace Tests;

static partial class Program
{
    static void VerifyIsolation()
    {
        Check(JsonSerializer.Deserialize<LocalSettings>("{}")!.IsolateBridge, "Protect older settings");
        foreach (int bits in new[] { 16, 24 })
        {
            float[] queue = [1, -1, 0, 0.5f];
            int head = 3, count = 3;
            int width = bits / 8;
            byte[] data = Enumerable.Repeat((byte)255, 8 * width).ToArray();
            ExclusiveCable.Fill(data, bits, queue, ref head, ref count);
            Check(head == 2 && count == 0 && data[width - 1] == 64 && data[3 * width - 1] == 127 &&
                data[5 * width - 1] == 128 && data.Skip(6 * width).All(b => b == 0), "PCM saturation, wrap and silence");
            for (int i = 0; i < 4; ++i)
            {
                var frame = data.AsSpan(i * width * 2, width * 2);
                Check(frame[..width].SequenceEqual(frame[width..]), "Stereo duplication");
            }
        }
    }

    static void CheckCableOutput()
    {
        var cable = Devices.Scan(false).Bridges.First(Devices.IsCableInput);
        using var devices = new MMDeviceEnumerator();
        foreach (var rate in new[] { 48000, 44100 })
        {
            using var sink = new LiveEngine.Sink(devices, cable.Id, rate, true);
            float[] silence = new float[rate / 5];
            sink.Queue(silence);
            sink.Drain();
            for (int i = 0; i < 30; ++i)
            {
                Check(sink.Signal.WaitOne(1500), "No exclusive render event");
                sink.Drain(true);
            }
            Console.WriteLine($"Exclusive {cable.Name} · {rate} Hz · 30 silent buffers");
        }
    }

    sealed class FakeGitHub(Func<HttpRequestMessage, HttpResponseMessage> get) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(get(request));
    }

    static async Task VerifyUpdates()
    {
        string name = "Sonora-Setup-2.0.0-x64.exe";
        string digest = new('a', 64);
        var json = JsonSerializer.SerializeToElement(new
        {
            draft = false, prerelease = false, tag_name = "v2.0.0",
            assets = new[] { new { name, size = 123, digest = "sha256:" + digest, state = "uploaded" },
                new { name = name + ".sig", size = 64, digest = "", state = "uploaded" } }
        });
        var next = ReleaseClient.Parse(json, new Version(1, 9, 0))!;
        Check(next.Name == name && next.Digest == digest && next.Size == 123, "Latest stable installer");
        Check(ReleaseClient.Parse(json, next.Version) == null && ReleaseClient.Parse(json, new Version(3, 0, 0)) == null,
            "Never reinstall or downgrade");
        var preview = JsonSerializer.SerializeToElement(new { draft = false, prerelease = true });
        Check(ReleaseClient.Parse(preview, new Version(1, 0, 0)) == null, "Skip preview builds");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signature = key.SignData(Encoding.UTF8.GetBytes($"{digest}  {name}"), HashAlgorithmName.SHA256);
        string publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        ReleaseClient.VerifySignature(next, signature, publicKey);
        try { ReleaseClient.VerifySignature(next with { Version = new Version(2, 0, 1) }, signature, publicKey); Check(false, "Version mismatch"); }
        catch (CryptographicException) { checks++; }
        try { ReleaseClient.VerifySignature(next, signature, ReleaseClient.PublicKey); Check(false, "Wrong publisher"); }
        catch (CryptographicException) { checks++; }
        foreach (int length in new[] { 2, 4 })
        {
            using var data = new MemoryStream(new byte[length]);
            try { await ReleaseClient.Copy(data, Stream.Null, 3, default); Check(false, "Incorrect length"); }
            catch (InvalidDataException) { checks++; }
        }
        int requests = 0;
        using var updates = new UpdateController(() => true, _ => Check(false, "Unexpected installation"), new FakeGitHub(req =>
        {
            ++requests;
            Check(req.RequestUri!.Host == "api.github.com" && req.Headers.UserAgent.Count == 1, "Fixed repository");
            return new(HttpStatusCode.OK) { Content = new StringContent(preview.GetRawText()) };
        }));
        await updates.Check();
        Check(updates.CanCheck && requests == 1 && updates.Status.Contains("последняя"), "Startup check completes without UI prompt");
        using var bad = new HttpClient(new FakeGitHub(_ =>
            new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://example.org/") } }));
        try
        {
            using var ignored = await new ReleaseClient(bad).Download(new Version(1,0,0), ".", new Progress<string>(), default);
            Check(false, "Metadata redirect");
        }
        catch (InvalidDataException) { checks++; }
        var setup = UpdateController.Setup(Path.GetFullPath(name), AppContext.BaseDirectory, true);
        Check(!setup.UseShellExecute && setup.ArgumentList.Contains("/VERYSILENT") &&
              setup.ArgumentList.Contains("/SONORAPORTABLE=1") && setup.ArgumentList.Contains("/SONORAUPDATE=tray") &&
              setup.ArgumentList.Contains("/NORESTART"), "In-place silent update in tray");
    }

    static async Task VerifySetup()
    {
        var version = ReleaseClient.Current;
        var name = $"Sonora-Setup-{version}-x64.exe";
        string path = Path.GetFullPath(Path.Combine("artifacts", name));
        using var source = File.OpenRead(path);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(source)).ToLowerInvariant();
        var release = new Release(version, source.Length, digest);
        using var file = new UpdateFile(release, source);
        ReleaseClient.VerifySignature(release, await File.ReadAllBytesAsync(path + ".sig"), ReleaseClient.PublicKey);
        bool live = true;
        int installs = 0;
        using var updates = new UpdateController(() => !live, _ => installs++);
        var pending = updates.InstallWhenIdle(file, default);
        Check(!pending.IsCompleted && installs == 0, "Wait for end of live session");
        live = false;
        await pending.WaitAsync(TimeSpan.FromSeconds(4));
        Check(installs == 1, "Resume installation once after stopping");
        live = true;
        using var shutdown = new CancellationTokenSource();
        pending = updates.InstallWhenIdle(file, shutdown.Token);
        shutdown.Cancel();
        try { await pending; Check(false, "Cancelled update"); }
        catch (OperationCanceledException) { Check(installs == 1, "Do not relaunch during shutdown"); }
        Console.WriteLine($"Verified publisher, installer and update deferral · {name}");
    }

    static async Task VerifyPublishedRelease()
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var progress = new Progress<string>(Console.WriteLine);
        var client = new ReleaseClient(http);
        var folder = Path.GetFullPath("artifacts/verified-release");
        using var file = await client.Download(new Version(0, 0, 0), folder, progress, timeout.Token);
        Check(file != null && file.Release.Version == ReleaseClient.Current, "Published release verified");
        Check(await client.Download(ReleaseClient.Current, folder, progress, timeout.Token) == null, "No repeat update");
        Console.WriteLine("GitHub · verified signature, size, hash and version · " + file!.Path);
    }
}
