using System.IO;
using System.Text.Json;

namespace UI.WPF.ViewModels;

internal sealed record LocalSettings(string? Input = null, string? Output = null, string? Bridge = null,
    bool Monitor = false, bool Muted = false, bool Dismissed = false, bool IsolateBridge = true)
{
    internal static LocalSettings Read(string path)
    {
        if (!File.Exists(path)) return new();
        using var file = File.OpenRead(path);
        if (file.Length > 65536) throw new InvalidDataException("Слишком большой файл настроек устройств.");
        return JsonSerializer.Deserialize<LocalSettings>(file) ?? throw new InvalidDataException("Пустые настройки устройств.");
    }

    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, this);
                file.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }
}
