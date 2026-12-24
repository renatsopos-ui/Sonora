using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using UI.WPF.ViewModels;

namespace UI.WPF.Updates;

internal sealed class UpdateController : Observable, IDisposable
{
    readonly CancellationTokenSource lifetime = new();
    readonly HttpClient http;
    readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sonora", "Updates");
    readonly Func<bool> canRestart;
    readonly Action<UpdateFile> install;
    bool running;
    string status = "Автоматическая проверка при запуске";
    public string Status { get => status; private set { status = value; Notify(); } }
    public string Title => $"Sonora {ReleaseClient.Current}  ·  GitHub";
    public bool CanCheck => !running;

    internal UpdateController(Func<bool> canRestart, Action<UpdateFile> install, HttpMessageHandler? handler = null)
    {
        this.canRestart = canRestart;
        this.install = install;
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    internal async Task Check()
    {
        if (running || lifetime.IsCancellationRequested) return;
        running = true;
        Notify(nameof(CanCheck));
        Status = "Проверяю обновления…";
        var token = lifetime.Token;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var progress = new Progress<string>(message => { if (running && !token.IsCancellationRequested) Status = message; });
            using var file = await new ReleaseClient(http).Download(ReleaseClient.Current, folder, progress, timeout.Token);
            if (file == null) { Status = "Установлена последняя версия"; return; }
            await InstallWhenIdle(file, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (CryptographicException) { Status = "Проверка подлинности не пройдена. Установка отменена."; }
        catch (HttpRequestException) { Status = "GitHub недоступен. Повторите проверку позже."; }
        catch (OperationCanceledException) { Status = "Истекло время ожидания. Повторите проверку."; }
        catch (Exception) { Status = "Не удалось обновить Sonora. Проверьте релиз, доступ к папке и свободное место."; }
        finally { running = false; Notify(nameof(CanCheck)); }
    }

    internal async Task InstallWhenIdle(UpdateFile file, CancellationToken token)
    {
        Status = $"Версия {file.Release.Version} готова. Установка начнётся после остановки эфира и завершения работы с настройками.";
        while (!canRestart()) await Task.Delay(1000, token);
        token.ThrowIfCancellationRequested();
        install(file);
    }

    internal async Task ClearInstalledDownload()
    {
        var token = lifetime.Token;
        try
        {
            // Setup can still hold its own executable when it relaunches Sonora.
            await Task.Delay(8000, token).ConfigureAwait(false);
            File.Delete(Path.Combine(folder, $"Sonora-Setup-{ReleaseClient.Current}-x64.exe"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException) { }
    }

    internal static ProcessStartInfo Setup(string installer, string directory, bool tray)
    {
        var info = new ProcessStartInfo(installer)
        {
            WorkingDirectory = Path.GetDirectoryName(installer)!,
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var arg in new[] { "/VERYSILENT", "/SP-", "/SUPPRESSMSGBOXES", "/NORESTART",
            "/NOCLOSEAPPLICATIONS", "/NORESTARTAPPLICATIONS", "/DIR=" + Path.TrimEndingDirectorySeparator(directory),
            "/SONORAUPDATE=" + (tray ? "tray" : "window") })
            info.ArgumentList.Add(arg);
        if (!Directory.EnumerateFiles(directory, "unins???.exe").Any())
            info.ArgumentList.Add("/SONORAPORTABLE=1");
        return info;
    }

    public void Dispose()
    {
        lifetime.Cancel();
        http.Dispose();
        lifetime.Dispose();
    }
}
