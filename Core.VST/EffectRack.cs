using Core.Audio;
using NAudio.Vst3;

namespace Core.VST;

public abstract class Effect : IDisposable
{
    public const int BlockSize = 512;
    public abstract string Id { get; }
    public abstract void Process(Span<float> input);
    public abstract byte[] Save();
    public abstract void Load(byte[] state);
    public abstract (int Width, int Height) Open(nint hwnd, float scale, Action<int, int> resize);
    public virtual void Idle() { }
    public abstract void Close();
    public abstract void Dispose();
}

public sealed class EffectRack : IEffects, IDisposable
{
    Dictionary<int, Effect> loaded = [];
    readonly object gate = new();
    public Effect? At(int index) => loaded.GetValueOrDefault(index);
    public static string[] Scan(string root)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };
        return Directory.EnumerateFiles(root, "*", options)
            .Where(x => Path.GetExtension(x).ToLowerInvariant() is ".dll" or ".vst3")
            .Where(x => !x.Contains(@"\x86-win\", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName).ToArray();
    }

    public void Add(Profile profile, string path, int restore = -1)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) throw new FileNotFoundException(path);
        var saved = restore < 0 ? null : profile.Plugins[restore];
        Effect effect = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".vst3" => new SteinbergEffect(path, profile.Rate, saved?.Id),
            ".dll" => new LegacyEffect(path, profile.Rate),
            _ => throw new NotSupportedException()
        };
        Attach(profile, path, effect, restore);
    }

    internal void Attach(Profile profile, string path, Effect effect, int restore = -1)
    {
        try
        {
            if (restore >= 0)
            {
                var saved = profile.Plugins[restore];
                if (saved.Id != effect.Id) throw new InvalidDataException("Плагин не соответствует пресету");
                if (saved.State.Length > 0) effect.Load(saved.State);
            }
            else
            {
                restore = profile.Plugins.Count;
                profile.Plugins.Add(new(Path.GetFileName(path), effect.Id, true, []));
            }
            loaded.Add(restore, effect);
            Apply(profile);
        }
        catch { effect.Dispose(); throw; }
    }

    Effect[] active = [];
    // The audio thread retains the same rack. Move its effects out together between blocks
    // so undo can reconnect the actual instances without loading any binaries from disk.
    public sealed class Suspension : IDisposable
    {
        readonly EffectRack owner;
        Dictionary<int, Effect>? saved;

        internal Suspension(EffectRack owner)
        {
            this.owner = owner;
            lock (owner.gate)
            {
                saved = owner.loaded;
                owner.loaded = [];
                owner.active = [];
            }
        }

        public void Restore(Profile profile)
        {
            lock (owner.gate)
            {
                if (saved == null || owner.loaded.Count != 0) throw new InvalidOperationException("Состав VST изменился.");
                owner.loaded = saved;
                saved = null;
                owner.Apply(profile);
            }
        }

        public void Dispose()
        {
            Dictionary<int, Effect> unused;
            lock (owner.gate)
            {
                if (saved == null) return;
                unused = saved;
                saved = null;
            }
            foreach (var effect in unused.Values) effect.Dispose();
        }
    }

    public Suspension Suspend() => new(this);

    public void Apply(Profile p) => Volatile.Write(ref active, p.Plugins.Select((x, i) => x.Enabled ? At(i) : null).OfType<Effect>().ToArray());
    public void Move(Profile p, int from, int to)
    {
        (p.Plugins[from], p.Plugins[to]) = (p.Plugins[to], p.Plugins[from]);
        loaded.Remove(from, out var a);
        loaded.Remove(to, out var b);
        if (a != null) loaded[to] = a;
        if (b != null) loaded[from] = b;
        Apply(p);
    }
    public void Remove(Profile p, int i)
    {
        lock (gate)
        {
            if (loaded.Remove(i, out var effect)) effect.Dispose();
            p.Plugins.RemoveAt(i);
            for (int j = i; j < p.Plugins.Count; j++)
                if (loaded.Remove(j + 1, out var next)) loaded[j] = next;
            Apply(p);
        }
    }
    public void Save(Profile p)
    {
        lock (gate)
            foreach (var (index, effect) in loaded)
                p.Plugins[index] = p.Plugins[index] with { State = effect.Save() };
    }
    public void Process(Span<float> block)
    {
        if (!Monitor.TryEnter(gate)) return;
        try
        {
            var effects = Volatile.Read(ref active);
            while (!block.IsEmpty)
            {
                var chunk = block[..Math.Min(Effect.BlockSize, block.Length)];
                foreach (var effect in effects) effect.Process(chunk);
                block = block[chunk.Length..];
            }
        }
        finally { Monitor.Exit(gate); }
    }
    public void Dispose()
    {
        lock (gate)
        {
            active = [];
            foreach (var effect in loaded.Values) effect.Dispose();
            loaded.Clear();
        }
    }
}

internal sealed class SteinbergEffect : Effect
{
    readonly Vst3Module module;
    readonly Vst3Plugin plugin;
    Vst3PluginView? view;
    readonly float[] input, output;
    public override string Id => plugin.ClassInfo.ClassId;

    public SteinbergEffect(string path, int rate, string? id)
    {
        module = Vst3Module.Load(path);
        try
        {
            var type = module.GetClasses().FirstOrDefault(c => c.IsEffect && (id == null || id == c.ClassId))
                ?? throw new InvalidDataException("В модуле нет подходящего VST3-эффекта");
            plugin = module.CreatePlugin(type, rate, BlockSize);
            if (plugin.InputChannelCount is < 1 or > 64 || plugin.OutputChannelCount is < 1 or > 64)
                throw new NotSupportedException("Нет подходящей аудиошины");
            input = new float[BlockSize * plugin.InputChannelCount];
            output = new float[BlockSize * plugin.OutputChannelCount];
        }
        catch { plugin?.Dispose(); module.Dispose(); throw; }
    }
    public override void Process(Span<float> block)
    {
        int n = plugin.InputChannelCount, m = plugin.OutputChannelCount;
        for (int i = 0; i < block.Length; i++) input.AsSpan(i * n, n).Fill(block[i]);
        plugin.Process(input, output, block.Length);
        for (int i = 0; i < block.Length; i++) block[i] = m == 1 ? output[i] : (output[i * m] + output[i * m + 1]) / 2;
    }
    public override byte[] Save() => plugin.SaveState();
    public override void Load(byte[] state) => plugin.LoadState(state);
    public override (int, int) Open(nint hwnd, float scale, Action<int, int> resize)
    {
        view = plugin.CreateView() ?? throw new NotSupportedException("У плагина нет редактора");
        view.Resized += (_, s) => resize(s.Width, s.Height);
        view.AttachTo(hwnd, scale);
        var size = view.GetSize();
        return (size.Width, size.Height);
    }
    public override void Close() { view?.Dispose(); view = null; }
    public override void Dispose() { Close(); plugin.Dispose(); module.Dispose(); }
}
