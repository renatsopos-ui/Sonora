using System.Runtime.InteropServices;

namespace Core.VST;

internal unsafe sealed class LegacyEffect : Effect
{
    // AEffect is laid out according to the native 64-bit VST 2.4 ABI.
    [StructLayout(LayoutKind.Sequential)]
    struct Native
    {
        public int Magic;
        public delegate* unmanaged[Cdecl]<Native*, int, int, nint, nint, float, nint> Dispatch;
        public nint Process;
        public delegate* unmanaged[Cdecl]<Native*, int, float, void> Set;
        public delegate* unmanaged[Cdecl]<Native*, int, float> Get;
        public int Programs, Parameters, Inputs, Outputs, Flags;
        public nint Host, Reserved;
        public int Delay, Quality, OutputQuality;
        public float Ratio;
        public nint Instance, User;
        public int Unique, Version;
        public delegate* unmanaged[Cdecl]<Native*, float**, float**, int, void> Replace;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate nint Callback(Native* fx, int op, int index, nint value, nint pointer, float opt);

    readonly nint library;
    readonly Callback callback;
    readonly float[] buffer;
    Native* fx;
    bool opened, active, editing, disposed;
    Action<int, int>? resize;
    public override string Id => $"VST2-{fx->Unique:X8}";

    nint Call(int op, int i = 0, nint value = 0, nint ptr = 0, float arg = 0) => fx->Dispatch(fx, op, i, value, ptr, arg);

    public LegacyEffect(string path, int rate) : this(rate, 0, NativeLibrary.Load(path)) { }

    internal LegacyEffect(int rate, nint entry, nint module = 0)
    {
        callback = (_, op, i, value, _, _) =>
        {
            if (op == 15 && resize != null) { resize(i, (int)value); return 1; }
            return op switch { 1 => 2400, 16 => rate, 17 => BlockSize, 23 => 2, 37 => 1, _ => 0 };
        };
        library = module;
        try
        {
            if (entry == 0 && !NativeLibrary.TryGetExport(library, "VSTPluginMain", out entry))
                entry = NativeLibrary.GetExport(library, "main");
            fx = ((delegate* unmanaged[Cdecl]<nint, Native*>)entry)(Marshal.GetFunctionPointerForDelegate(callback));
            if (fx == null || fx->Magic != 0x56737450 || fx->Dispatch == null)
                throw new InvalidDataException("Это не VST2");
            Call(0); opened = true;
            if (fx->Inputs is < 1 or > 2 || fx->Outputs is < 1 or > 2 || fx->Replace == null || fx->Parameters is < 0 or > 65536)
                throw new NotSupportedException("Требуется моно/стерео VST2 с processReplacing");
            buffer = new float[4 * BlockSize];
            Call(10, arg: rate); Call(11, value: BlockSize); Call(12, value: 1); active = true;
            Call(71);
        }
        catch { Dispose(); throw; }
    }

    public override void Process(Span<float> block)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(block.Length, BlockSize);
        block.CopyTo(buffer);
        block.CopyTo(buffer.AsSpan(BlockSize));
        fixed (float* start = buffer)
        {
            float** channels = stackalloc float*[4];
            for (int i = 0; i < 4; i++) channels[i] = start + i * BlockSize;
            fx->Replace(fx, channels, channels + 2, block.Length);
            for (int i = 0; i < block.Length; i++)
                block[i] = fx->Outputs == 1 ? channels[2][i] : (channels[2][i] + channels[3][i]) / 2;
        }
    }
    public override byte[] Save()
    {
        if ((fx->Flags & 32) != 0)
        {
            nint ptr = 0;
            long length = Call(23, 1, ptr: (nint)(&ptr));
            if (length > 0 && length <= 16777216 && ptr != 0) return new ReadOnlySpan<byte>((void*)ptr, (int)length).ToArray();
            throw new InvalidDataException("Ошибка чтения VST2 chunk");
        }
        if (fx->Get == null) return [];
        var bytes = new byte[fx->Parameters * 4];
        var parameters = MemoryMarshal.Cast<byte, float>(bytes);
        for (int i = 0; i < parameters.Length; i++) parameters[i] = fx->Get(fx, i);
        return bytes;
    }
    public override void Load(byte[] state)
    {
        if ((fx->Flags & 32) != 0)
        {
            fixed (byte* ptr = state) Call(24, 1, state.Length, (nint)ptr);
            return;
        }
        if (state.Length != fx->Parameters * 4 || fx->Set == null) throw new InvalidDataException("Параметры несовместимы");
        var parameters = MemoryMarshal.Cast<byte, float>(state);
        for (int i = 0; i < parameters.Length; i++)
            if (float.IsFinite(parameters[i])) fx->Set(fx, i, Math.Clamp(parameters[i], 0, 1));
    }

    public override (int, int) Open(nint hwnd, float scale, Action<int, int> resize)
    {
        if ((fx->Flags & 1) == 0) throw new NotSupportedException("Редактор недоступен");
        this.resize = resize;
        Call(14, ptr: hwnd); editing = true;
        short* rect = null;
        Call(13, ptr: (nint)(&rect));
        return rect == null ? (640, 480) : (rect[3] - rect[1], rect[2] - rect[0]);
    }
    public override void Idle() { if (editing) Call(19); }
    public override void Close() { if (editing) Call(15); editing = false; resize = null; }
    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Close();
        if (active) { Call(72); Call(12); }
        if (opened) Call(1);
        if (library != 0) NativeLibrary.Free(library);
        GC.KeepAlive(callback);
    }
}
