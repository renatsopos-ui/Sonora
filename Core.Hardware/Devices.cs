using Microsoft.Win32;
using NAudio.CoreAudioApi;
using System.Management;

namespace Core.Hardware;

public enum Microphone { Studio, QuadCast, QuadCast2, FifineAM8 }
public sealed record Endpoint(string Id, string Name, bool Bridge, Microphone Model, int Rate)
{
    public override string ToString() => Name;
}
public sealed record Devices(Endpoint[] Inputs, Endpoint[] Outputs, Endpoint[] Bridges)
{
    public static bool IsBridge(string name) =>
        new[] { "Virtual Mic Bridge", "Virtual Audio Cable", "VB-Audio", "Voicemeeter", "CABLE Input", "CABLE Output", "CABLE In 16 Ch", "SYSVAD" }
        .Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));

    public static bool IsCableInput(Endpoint? endpoint) =>
        endpoint?.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase) == true;

    public static Microphone Recognize(string description)
    {
        string key = description.Replace(" ", "").Replace("-", "").ToUpperInvariant();
        if (key.Contains("QUADCAST2")) return Microphone.QuadCast2;
        if (key.Contains("QUADCAST")) return Microphone.QuadCast;
        if (key.Contains("VID_3142&PID_A010") ||
           key.Contains("AM8") && (key.Contains("FIFINE") || key.Contains("3142") || key.Contains("MIC")))
            return Microphone.FifineAM8;
        return Microphone.Studio;
    }

    static Dictionary<Guid, string> Usb()
    {
        var result = new Dictionary<Guid, string>();
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'");
            using var rows = search.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    string? id = row["PNPDeviceID"] as string;
                    if (id == null || !new[] { "VID_0951", "VID_03F0", "VID_3142" }.Any(v => id.Contains(v, StringComparison.OrdinalIgnoreCase))) continue;
                    using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
                    if (Guid.TryParse(key?.GetValue("ContainerID") as string, out Guid guid) && guid != Guid.Empty)
                        result[guid] = result.GetValueOrDefault(guid) + " " + id + " " + row["Name"];
                }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or System.Security.SecurityException) { }
        return result;
    }
    public static Devices Scan(bool usb = true)
    {
        using var e = new MMDeviceEnumerator();
        var ids = usb ? Usb() : [];
        List<Endpoint> Read(DataFlow flow)
        {
            List<Endpoint> list = [];
            foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
                using (d)
                {
                    try
                    {
                        string label = d.FriendlyName;
                        string hint = label + " " + d.DeviceFriendlyName;
                        var container = new PropertyKey(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
                        if (ids.Count > 0 && d.Properties.Contains(container) && Guid.TryParse(d.Properties[container].Value?.ToString(), out var guid)
                            && ids.TryGetValue(guid, out string? match)) hint += " " + match;
                        else if (hint.Contains("fifine", StringComparison.OrdinalIgnoreCase))
                        {
                            var candidates = ids.Values.Where(x => x.Contains("fifine", StringComparison.OrdinalIgnoreCase)).ToArray();
                            if (candidates.Length == 1) hint += " " + candidates[0];
                        }
                        using var client = d.AudioClient;
                        list.Add(new(d.ID, label, IsBridge(label) || IsBridge(d.DeviceFriendlyName), Recognize(hint), client.MixFormat.SampleRate));
                    }
                    catch (System.Runtime.InteropServices.COMException) { }
                }
            if (e.HasDefaultAudioEndpoint(flow, Role.Multimedia))
            {
                using var def = e.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                return list.OrderByDescending(x => x.Id == def.ID).ToList();
            }
            return list;
        }
        var outputs = Read(DataFlow.Render);
        return new(Read(DataFlow.Capture).Where(x => !x.Bridge).ToArray(),
            outputs.Where(x => !x.Bridge).ToArray(), outputs.Where(x => x.Bridge).OrderByDescending(IsCableInput).ToArray());
    }
}
