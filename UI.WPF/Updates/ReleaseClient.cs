using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UI.WPF.Updates;

internal sealed record Release(Version Version, long Size, string Digest)
{
    internal string Name => $"Sonora-Setup-{Version}-x64.exe";
}

internal sealed class UpdateFile(Release release, FileStream handle) : IDisposable
{
    internal Release Release => release;
    internal string Path => handle.Name;
    public void Dispose() => handle.Dispose();
}

internal sealed class ReleaseClient(HttpClient http)
{
    internal const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEd1xdSidwfm9ZdJ3AaxDHaL1D+GZqn3IrTglVHRBzStm6lnlSeY+m5ddc/ZDM4FRXNlCnjeNj7M93xLkY0ihA6w==";
    const string Repo = "renatsopos-ui/Sonora";
    const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
    const int MaxBytes = 256 * 1024 * 1024;
    internal static Version Current { get; } = Version.Parse(typeof(ReleaseClient).Assembly.GetName().Version!.ToString(3));

    internal static Release? Parse(JsonElement json, Version current)
    {
        if (json.GetProperty("draft").GetBoolean() || json.GetProperty("prerelease").GetBoolean()) return null;
        string? tag = json.GetProperty("tag_name").GetString();
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != "v" + version)
            throw new InvalidDataException("Некорректная версия релиза");
        if (version <= current) return null;
        string name = $"Sonora-Setup-{version}-x64.exe";
        var assets = json.GetProperty("assets").EnumerateArray().ToArray();
        JsonElement Find(string file) => assets.Single(a => a.GetProperty("name").GetString() == file &&
            a.GetProperty("state").GetString() == "uploaded");
        var installer = Find(name);
        long size = installer.GetProperty("size").GetInt64();
        var digest = installer.GetProperty("digest").GetString();
        if (size is <= 0 or > MaxBytes || Find(name + ".sig").GetProperty("size").GetInt64() != 64 ||
            digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException("Неполный релиз");
        return new(version, size, digest[7..].ToLowerInvariant());
    }

    internal static void VerifySignature(Release release, byte[] signature, string publicKey)
    {
        using var verifier = ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
        byte[] signed = Encoding.UTF8.GetBytes($"{release.Digest}  {release.Name}");
        if (!verifier.VerifyData(signed, signature, HashAlgorithmName.SHA256))
            throw new CryptographicException("Подпись релиза не совпадает");
    }

    async Task<HttpResponseMessage> Get(string url, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int i = 0; i < 4; ++i)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd($"Sonora/{Current}");
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location is not Uri location)
                    throw new HttpRequestException("GitHub", null, response.StatusCode);
                uri = new Uri(uri, location);
                if (url == Latest || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                    uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github.com"))
                    throw new InvalidDataException("Недопустимый адрес загрузки");
            }
        }
        throw new InvalidDataException("Слишком много перенаправлений");
    }

    internal async Task<UpdateFile?> Download(Version current, string folder, IProgress<string> progress,
        CancellationToken token)
    {
        Release? release;
        using (var metadata = await Get(Latest, token).ConfigureAwait(false))
        {
            await metadata.Content.LoadIntoBufferAsync(1024 * 1024).WaitAsync(token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(await metadata.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            release = Parse(doc.RootElement, current);
        }
        if (release == null) return null;
        string url = $"https://github.com/{Repo}/releases/download/v{release.Version}/{release.Name}";
        using (var sig = await Get(url + ".sig", token).ConfigureAwait(false))
        {
            await sig.Content.LoadIntoBufferAsync(64).WaitAsync(token).ConfigureAwait(false);
            VerifySignature(release, await sig.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false), PublicKey);
        }
        progress.Report($"Загружаю Sonora {release.Version}…");
        using var response = await Get(url, token).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, release.Name);
        File.Delete(path);
        try
        {
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await Copy(stream, output, release.Size, token).ConfigureAwait(false);
            // Keep the verified file read-locked until Windows has opened the installer.
            var handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            try
            {
                var hash = await SHA256.HashDataAsync(handle, token).ConfigureAwait(false);
                if (handle.Length != release.Size || !Convert.ToHexString(hash).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new CryptographicException("Контрольная сумма не совпадает");
                return new UpdateFile(release, handle);
            }
            catch { handle.Dispose(); throw; }
        }
        catch { File.Delete(path); throw; }
    }

    internal static async Task Copy(Stream source, Stream output, long size, CancellationToken token)
    {
        byte[] buffer = new byte[65536];
        while (true)
        {
            int read = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read == 0) break;
            size -= read;
            if (size < 0) throw new InvalidDataException("Превышен размер файла");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        if (size != 0) throw new InvalidDataException("Загрузка прервана");
    }
}
