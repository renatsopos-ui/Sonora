using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Core.Audio;
using Core.VST;

namespace UI.WPF.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Notify([CallerMemberName] string? key = null) => PropertyChanged?.Invoke(this, new(key));
}

public sealed class Command(Action<object?> run) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => run(parameter);
}

public interface IDialogs
{
    string? Preset(bool write);
    string? Folder();
    string? Plugin(string name);
    bool Confirm(string message);
    void Editor(string name, Effect effect);
}

public sealed class Dial(string title, double min, double max, string suffix, Func<double> get, Action<double> set) : Observable
{
    public string Title => title;
    public double Min => min;
    public double Max => max;
    public double Value
    {
        get => get();
        set
        {
            double next = Math.Round(Math.Clamp(value, min, max), 2);
            if (Math.Abs(next - get()) < 0.0001) return;
            set(next);
            Notify(); Notify(nameof(Label));
        }
    }
    public string Label => $"{Value:0.##} {suffix}";
}

public sealed record Group(string Title, Dial[] Controls);
public sealed record Navigation(string Icon, string Title, string Caption, string ResetHint);

public sealed class Module(Profile p, Stage stage, Action update) : Observable
{
    static readonly string[] Names = ["Preamp", "De-Hum", "Spectral NR", "Noise Gate", "De-Esser", "EQ · 10", "Modeling", "Compressor", "VST"];
    public Stage Stage => stage;
    public string Name => Names[(int)stage];
    public bool Active
    {
        get => !p.Bypassed.Contains(stage);
        set
        {
            if (value) p.Bypassed.Remove(stage); else p.Bypassed.Add(stage);
            Notify(); update();
        }
    }
}

public sealed class BandControl : Observable
{
    readonly Band[] bands;
    readonly Action update;
    public int Index { get; }
    public string Label => $"{Index + 1:00}";
    public Filter[] Types { get; } = Enum.GetValues<Filter>();
    public Band Current => bands[Index];
    public Filter Type { get => Current.Type; set => Change(Current with { Type = value }); }
    public Dial Frequency { get; }
    public Dial Resonance { get; }
    public Dial Gain { get; }
    public BandControl(Band[] bands, int index, Action update)
    {
        this.bands = bands; Index = index; this.update = update;
        Frequency = new("Частота", 20, 20000, "Hz", () => Current.Hz, x => Change(Current with { Hz = x }));
        Resonance = new("Q", 0.1, 18, "", () => Current.Q, x => Change(Current with { Q = x }));
        Gain = new("Gain", -24, 24, "dB", () => Current.Gain, x => Change(Current with { Gain = x }));
    }
    void Change(Band band)
    {
        bands[Index] = band;
        Notify(nameof(Type)); update();
    }
}

public sealed class PluginItem(MainViewModel vm, int index, bool loaded) : Observable
{
    public int Index => index;
    public string Name => vm.P.Plugins[index].File;
    public string Status => loaded ? "GUI" : "Подключить";
    public bool Enabled
    {
        get => vm.P.Plugins[index].Enabled;
        set
        {
            vm.P.Plugins[index] = vm.P.Plugins[index] with { Enabled = value };
            vm.Rack.Apply(vm.P);
            vm.ScheduleSave();
            Notify();
        }
    }
}
