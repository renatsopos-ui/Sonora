using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Core.Hardware;

public sealed class DeviceWatcher : IMMNotificationClient, IDisposable
{
    readonly MMDeviceEnumerator devices = new();
    long changed;
    int follow;
    public DeviceWatcher()
    {
        try { devices.RegisterEndpointNotificationCallback(this); }
        catch { devices.Dispose(); throw; }
    }

    void Mark() => Interlocked.Exchange(ref changed, Environment.TickCount64);
    public bool TryRead(out bool followDefault)
    {
        followDefault = false;
        long last = Volatile.Read(ref changed);
        if (last == 0 || Environment.TickCount64 - last < 500 || Interlocked.CompareExchange(ref changed, 0, last) != last) return false;
        followDefault = Interlocked.Exchange(ref follow, 0) != 0;
        return true;
    }
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id)
    {
        if (flow != DataFlow.Capture || role != Role.Multimedia) return;
        Interlocked.Exchange(ref follow, 1);
        Mark();
    }
    public void OnDeviceStateChanged(string id, DeviceState state) => Mark();
    public void OnDeviceAdded(string id) => Mark();
    public void OnDeviceRemoved(string id) => Mark();
    public void OnPropertyValueChanged(string id, PropertyKey key)
    {
        if (key.formatId == new Guid("a45c254e-df1c-4efd-8020-67d146a850e0") && key.propertyId == 14) Mark();
    }
    public void Dispose()
    {
        try { devices.UnregisterEndpointNotificationCallback(this); }
        finally { devices.Dispose(); }
    }
}
