using System.Text.Json;
using System.Windows.Controls;
using Core.Audio;
using Core.Audio.DSP;
using Core.Audio.DSP.MicEmulation;
using UI.WPF;
using UI.WPF.Controls;
using UI.WPF.ViewModels;

namespace Tests;

static partial class Program
{
    static void VerifyVoices()
    {
        double minGain = 100;
        foreach (var rate in new[] { 44100, 48000 })
        foreach (var source in Enum.GetValues<Source>())
        {
            var input = new Profile
            {
                Rate = rate, Exclusive = true, Lights = Lighting.Spectrum, Gain = -8,
                Model = new() { Source = source, Custom = [new(Filter.Bell, 330, 1, 5)] },
                Plugins = [new("keep.dll", "test", true, [5])], Bypassed = []
            };
            var original = JsonSerializer.Serialize(input);
            var variants = new HashSet<string>();
            foreach (var voice in VoicePreset.Catalog)
            foreach (var loud in voice.OnlyLoud ? new[] { true } : new[] { false, true })
            {
                var p = voice.Build(input, loud);
                p.Validate();
                Check(p.Rate == rate && p.Exclusive && p.Lights == input.Lights && p.Plugins == input.Plugins, "Keep routing and rack");
                Check(p.Model.Source == source && p.Model.Target == voice.Microphone && p.Model.Custom.Length == 0,
                    "Use active microphone compensation");
                Check(p.Bypassed.IsSupersetOf([Stage.Denoise, Stage.Hum, Stage.Gate, Stage.Vst]) && p.Reduction == 0,
                    "No suppression or gate");
                Check(!p.Bypassed.Contains(Stage.Preamp) && !p.Bypassed.Contains(Stage.Compressor) && p.Ceiling == -1, "Loudness chain");
                Check(variants.Add(JsonSerializer.Serialize(p)) && VoicePreset.SameSound(p, voice.Build(p, loud)),
                    "Unique and repeatable variant");
                var dsp = new Processor(p);
                float[] block = new float[480];
                double energy = 0;
                for (int j = 0; j < 50; j++)
                {
                    for (int i = 0; i < block.Length; i++)
                        block[i] = (float)(0.004 * Math.Sin(2 * Math.PI * 230 * (i + j * block.Length) / rate));
                    dsp.Process(block);
                    if (j >= 40) foreach (var sample in block) energy += sample * sample;
                }
                var gain = 20 * Math.Log10(Math.Sqrt(energy / 4800) / (0.004 / Math.Sqrt(2)));
                Check(double.IsFinite(gain) && gain > (loud ? 32 : 7), "Quiet input gain " + voice.Name);
                if (loud) minGain = Math.Min(minGain, gain);
                for (int i = 0; i < block.Length; i++) block[i] = (i % 7 == 0) ? 1 : -0.75f;
                dsp.Process(block);
                Check(block.All(x => float.IsFinite(x) && Math.Abs(x) <= 0.891252), "Limiter at -1 dBFS");
            }
            Check(variants.Count == 9 && JsonSerializer.Serialize(input) == original, "Nine independent sounds");
        }
        Console.WriteLine($"Quiet-input test · minimum gain in loud mode at 230 Hz {minGain:F1} dB");
        var flat = new Profile { Bypassed = Enum.GetValues<Stage>().ToHashSet() };
        var processor = new LiveProcessor(flat, null);
        var next = VoicePreset.Catalog.Last().Build(flat, true);
        float[] samples = new float[480];
        Array.Fill(samples, 0.001f);
        processor.Process(samples);
        processor.Update(next, true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        processor.Process(samples);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated == 0 && samples[239] == 0 && samples[240] > 0 && samples[240] < samples[^1], "Click-free transition without allocation");
        processor.Update(flat, true);
        processor.Process(samples.AsSpan(0, 1));
        Check(samples[0] == 0, "One-sample switch");
    }

    static async Task VerifyVoiceButtons(MainWindow window, MainViewModel vm, string home)
    {
        window.ShowInTaskbar = false;
        window.Restore();
        vm.Page = (int)Section.Presets;
        await Task.Delay(200);
        var panel = (VoicePresetsView)window.FindName("PresetPanel");
        var list = (ListBox)panel.FindName("Voices");
        var apply = (Button)panel.FindName("ApplyVoice");
        var loud = (CheckBox)panel.FindName("LoudToggle");
        var back = (Button)window.FindName("SectionReset");
        Check(panel.IsVisible && list.Items.Count == 5 && !back.IsEnabled, "Preset tab visible, no stale undo");
        var previous = JsonSerializer.Serialize(vm.P);
        list.SelectedIndex = 1;
        loud.IsChecked = true;
        await Task.Delay(100);
        Check(vm.VeryLoud && vm.VoicePreview.Model.Target == Target.SM7B && vm.VoicePreview.Gain == 30, "Loud preview");
        Check(previous == JsonSerializer.Serialize(vm.P) && vm.Muted && !vm.Live, "Browsing keeps current settings");
        Capture(window, "preset-preview");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.VoiceApplied && !apply.IsEnabled && back.IsEnabled && vm.P.Gain == 30, "Apply loud profile");
        list.SelectedIndex = 4;
        await Task.Delay(70);
        Check(!loud.IsEnabled && loud.IsChecked == true && apply.IsEnabled, "Standalone loud preset");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(70);
        Check(vm.P.Model.Target == Target.Neutral && vm.P.Bypassed.Contains(Stage.Gate), "Dry loud output");
        list.SelectedIndex = 2;
        loud.IsChecked = false;
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.P.Model.Target == Target.C800G && vm.P.Gain == 10 && vm.Muted && vm.Lights == Lighting.Spectrum, "Switch without changing local settings");
        window.Width = window.MinWidth;
        await Task.Delay(150);
        Capture(window, "preset-narrow");
        Check(apply.IsVisible && apply.ActualWidth >= 120, "Compact preset layout");

        vm.SaveNow();
        var third = new MainWindow(false, home) { ShowInTaskbar = false };
        var restart = (MainViewModel)third.DataContext;
        await restart.Initialize();
        restart.Page = (int)Section.Presets;
        Check(restart.VoiceApplied && restart.SelectedVoice.Microphone == Target.C800G, "Active preset detected on restart");
        await restart.Run("resetSection");
        Check(JsonSerializer.Serialize(restart.P) == previous && restart.Muted, "Restore original sound after several presets and restart");
        await restart.Run("resetSection");
        Check(restart.VoiceApplied && restart.P.Model.Target == Target.C800G, "Undo restore");
        third.Quit();
        back.Command.Execute(back.CommandParameter);
        Check(JsonSerializer.Serialize(vm.P) == previous && vm.Muted, "Return to original sound via button");
    }
}
