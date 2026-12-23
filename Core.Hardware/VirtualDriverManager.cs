using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Core.Hardware;

public enum DriverAction { Install, Repair, Remove }

public static class VirtualDriverManager
{
    static readonly string Package = Path.Combine(AppContext.BaseDirectory, "Assets", "Drivers", "VirtualAudio", "VirtualMicBridge.msi");
    static readonly string? Pin = typeof(VirtualDriverManager).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a => a.Key == "BridgeSHA256")?.Value;
    public static bool Available => File.Exists(Package) && Pin is { Length: 64 };

    public static async Task<string> Run(DriverAction operation)
    {
        if (!Available) throw new FileNotFoundException("В сборке нет подписанного VirtualMicBridge.msi. Можно подключить установленный виртуальный кабель и обновить список.");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10) || !Environment.Is64BitOperatingSystem)
            throw new PlatformNotSupportedException("Требуется Windows 10/11 x64");
        using var file = new FileStream(Package, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(Pin, StringComparison.OrdinalIgnoreCase)
            || !await Task.Run(() => Trusted(Package))) throw new InvalidDataException("Проверка SHA-256 или Authenticode не пройдена");
        string action = operation switch
        {
            DriverAction.Install => "/i",
            DriverAction.Repair => "/fa",
            DriverAction.Remove => "/x",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = $"{action} \"{Package}\" /quiet /norestart"
        };
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Не удалось запустить Windows Installer");
        await process.WaitForExitAsync();
        if (process.ExitCode is 3010 or 1641) return "Для завершения Windows запрашивает перезагрузку";
        if (process.ExitCode != 0) throw new InvalidOperationException($"Windows Installer · код {process.ExitCode}");
        if (operation == DriverAction.Remove) return "Пакет Virtual Mic Bridge удалён";
        for (int i = 0; i < 30; i++)
        {
            await Task.Delay(500);
            if ((await Task.Run(() => Devices.Scan(false))).Bridges.Any(d => d.Name.Contains("Virtual Mic Bridge", StringComparison.OrdinalIgnoreCase)))
                return "Virtual Mic Bridge подключён";
        }
        return "MSI завершён. Устройство пока не появилось. Проверьте драйвер в настройках.";
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative { public uint Size; public nint Path, Handle, KnownSubject; }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public nint Policy, Sip;
        public uint UI, Revocation, Choice;
        public nint File;
        public uint Action;
        public nint State, Url;
        public uint Flags, Context;
        public nint Signature;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);

    internal static unsafe bool Trusted(string fileName)
    {
        var policy = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* path = fileName)
        {
            FileInfoNative source = new() { Size = (uint)sizeof(FileInfoNative), Path = (nint)path };
            TrustData data = new() { Size = (uint)sizeof(TrustData), UI = 2, Revocation = 1, Choice = 1, File = (nint)(&source), Action = 1 };
            try { return WinVerifyTrust(-1, ref policy, ref data) == 0; }
            finally { data.Action = 2; WinVerifyTrust(-1, ref policy, ref data); }
        }
    }
}
