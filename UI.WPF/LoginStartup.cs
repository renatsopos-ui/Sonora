using System.IO;
using System.Runtime.InteropServices;

namespace UI.WPF;

internal sealed class LoginStartup
{
    readonly string folder;
    readonly string executable;
    internal string Shortcut => Path.Combine(folder, "Sonora.lnk");

    internal LoginStartup(string? folder = null, string? executable = null)
    {
        this.folder = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        this.executable = executable ?? Path.Combine(AppContext.BaseDirectory, "Sonora.exe");
    }

    public bool Enabled => File.Exists(Shortcut) && IsSonoraShortcut();

    bool IsSonoraShortcut()
    {
        string? target = null;
        string? arguments = null;
        WithShortcut(Shortcut, shortcut =>
        {
            target = shortcut.TargetPath;
            arguments = shortcut.Arguments;
        });
        return string.Equals(Path.GetFileName(target), "Sonora.exe", StringComparison.OrdinalIgnoreCase)
            && arguments == "--tray";
    }

    public void Set(bool enable)
    {
        if (!Path.IsPathFullyQualified(folder) || !Path.IsPathFullyQualified(executable))
            throw new InvalidOperationException("Не удалось определить каталог автозагрузки.");
        bool exists = File.Exists(Shortcut);
        if (exists && !IsSonoraShortcut()) throw new IOException("Ярлык Sonora.lnk уже занят другим приложением.");
        if (!enable)
        {
            if (exists) File.Delete(Shortcut);
            return;
        }
        if (!File.Exists(executable)) throw new FileNotFoundException("Sonora.exe не найден.");
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $"Sonora-{Guid.NewGuid():N}.lnk");
        try
        {
            WithShortcut(temporary, shortcut =>
            {
                shortcut.TargetPath = executable;
                shortcut.WorkingDirectory = Path.GetDirectoryName(executable);
                shortcut.Arguments = "--tray";
                shortcut.Description = "Sonora · Live DSP";
                shortcut.Save();
            });
            File.Move(temporary, Shortcut, exists);
        }
        finally { File.Delete(temporary); }
    }

    static void WithShortcut(string path, Action<dynamic> action)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell", true)!;
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try { action(link); }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}
