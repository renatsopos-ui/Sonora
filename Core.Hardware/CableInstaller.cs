using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Core.Hardware;

public static class CableInstaller
{
    const string Name = "VBCABLE_Driver_Pack46.zip";
    const string ArchiveHash = "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90";
    const string SetupName = "VBCABLE_Setup_x64.exe";
    static readonly string[] SignedFiles = [SetupName, "vbaudio_cable64_win10.cat", "vbaudio_cable64_win10.sys"];
    internal static readonly string Package = Path.Combine(AppContext.BaseDirectory, "Assets", "Drivers", "VirtualAudio", Name);
    public static bool Available => File.Exists(Package);

    public static async Task<string> RunAsync(IProgress<string> progress)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10) || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Этот установщик предназначен для Windows 10/11 x64.");

        progress.Report("Проверяю архив и подписи VB-CABLE…");
        using var prepared = await Task.Run(() => Prepare(Package));
        progress.Report("Подтвердите запрос Windows и выберите Install Driver в окне VB-Audio.");
        try
        {
            using var installer = Process.Start(new ProcessStartInfo(prepared.Setup)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = prepared.Folder
            }) ?? throw new InvalidOperationException("Windows не запустила установщик VB-CABLE.");
            await installer.WaitForExitAsync();
            if (installer.ExitCode != 0)
                return $"Окно VB-Audio закрыто с кодом {installer.ExitCode}. Проверьте сообщение установщика.";
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            return "Запрос прав отменён. Установщик VB-CABLE не запущен.";
        }

        progress.Report("Проверяю, появился ли CABLE Input…");
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var current = await Task.Run(() => Devices.Scan(false));
            if (current.Bridges.Any(Devices.IsCableInput))
                return "CABLE Input найден. После установки перезагрузите ПК и выберите CABLE Output в Discord или OBS.";
            await Task.Delay(750);
        }
        return "CABLE Input пока не найден. Если установка завершилась, перезагрузите Windows.";
    }

    internal static PreparedCable Prepare(string archivePath)
    {
        using var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length != 1324680 || Convert.ToHexString(SHA256.HashData(file)) != ArchiveHash)
            throw new InvalidDataException("Архив VB-CABLE отличается от оригинала. Загрузите пакет с сайта VB-Audio.");
        file.Position = 0;
        var prepared = new PreparedCable();
        try
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
                prepared.Unpack(entry);
            foreach (string signed in SignedFiles)
                if (!VirtualDriverManager.Trusted(Path.Combine(prepared.Folder, signed)))
                    throw new InvalidDataException($"Windows не подтвердила подпись {signed}. Установка остановлена.");
            return prepared;
        }
        catch
        {
            prepared.Dispose();
            throw;
        }
    }

    internal sealed class PreparedCable : IDisposable
    {
        readonly List<FileStream> locks = [];
        readonly List<string> files = [];
        public string Folder { get; } = Directory.CreateTempSubdirectory("Sonora-VBCABLE-").FullName;
        public string Setup => Path.Combine(Folder, SetupName);

        public void Unpack(ZipArchiveEntry entry)
        {
            if (string.IsNullOrEmpty(entry.Name) || entry.FullName != entry.Name || entry.Name is "." or ".."
                || entry.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Некорректная структура VB-CABLE.");
            string name = Path.Combine(Folder, entry.Name);
            using var source = entry.Open();
            using (var output = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                files.Add(name);
                source.CopyTo(output);
            }
            // Keep the verified contents read-only until the vendor setup window exits.
            var locked = new FileStream(name, FileMode.Open, FileAccess.Read, FileShare.Read);
            locks.Add(locked);
            using var expected = entry.Open();
            if (!SHA256.HashData(locked).SequenceEqual(SHA256.HashData(expected)))
                throw new InvalidDataException("Файлы VB-CABLE изменены после извлечения.");
        }

        public void Dispose()
        {
            foreach (var stream in locks) stream.Dispose();
            foreach (var name in files)
            {
                try { File.Delete(name); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning(ex.Message); }
            }
            try { Directory.Delete(Folder, false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning(ex.Message); }
        }
    }
}
