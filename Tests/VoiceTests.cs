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
        VerifySoyuz();
        VerifyStudio();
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
            foreach (var loud in voice.OnlyLoud ? new[] { true } : voice.Clean ? new[] { false } : new[] { false, true })
            {
                var p = voice.Build(input, loud);
                p.Validate();
                Check(p.Rate == rate && p.Exclusive && p.Lights == input.Lights && p.Plugins == input.Plugins, "Keep routing and rack");
                Check(p.Model.Source == (voice.TunedFor ?? source) && p.Model.Target == voice.Microphone && p.Model.Custom.Length == 0,
                    "Use intended microphone compensation");
                if (voice.Clean)
                    Check(p.Bypassed.SetEquals([Stage.Vst]) && p.Reduction > 0 &&
                        VoicePreset.SameSound(p, voice.Build(input, true)), "Studio cleanup with no loud override");
                else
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
                Check(voice.Clean ? energy == 0 : double.IsFinite(gain) && gain > (loud ? 32 : 7), "Quiet input " + voice.Name);
                if (loud) minGain = Math.Min(minGain, gain);
                for (int i = 0; i < block.Length; i++) block[i] = (i % 7 == 0) ? 1 : -0.75f;
                dsp.Process(block);
                Check(block.All(x => float.IsFinite(x) && Math.Abs(x) <= 0.891252), "Limiter at -1 dBFS");
            }
            Check(variants.Count == 15 && JsonSerializer.Serialize(input) == original, "Fifteen independent sounds");
        }
        Console.WriteLine($"Quiet-input test · minimum gain in loud mode at 230 Hz {minGain:F1} dB");
        var flat = new Profile { Bypassed = Enum.GetValues<Stage>().ToHashSet() };
        var processor = new LiveProcessor(flat, null);
        var next = VoicePreset.Catalog.Single(x => x.OnlyLoud).Build(flat, true);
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

    static void VerifyStudio()
    {
        foreach (var rate in new[] { 44100, 48000 })
        foreach (var voice in VoicePreset.Catalog.Where(x => x.Clean))
        {
            var source = voice.Studio == StudioVoice.Dynamic ? Source.FifineAM8 : Source.QuadCast2;
            var p = voice.Build(new Profile { Rate = rate, Model = new() { Source = source } }, false);
            float[] ProcessWith(double reduction)
            {
                var dsp = new Processor(p with { Reduction = reduction });
                var data = new float[2 * rate];
                for (int i = 0; i < data.Length; i++)
                {
                    double phase = 2 * Math.PI * i / rate;
                    double signal = i >= rate / 2 && i < rate ? 0.04 * Math.Sin(230 * phase) : 0;
                    data[i] = (float)(signal + 0.002 * Math.Sin(3790 * phase));
                }
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < data.Length; i += 317)
                    dsp.Process(data.AsSpan(i, Math.Min(317, data.Length - i)));
                Check(GC.GetAllocatedBytesForCurrentThread() == before, "Studio callback allocations");
                Check(data.Take(rate / 2).All(x => x == 0) && data.TakeLast(rate / 5).All(x => Math.Abs(x) < 0.00001),
                    "Gate rejects quiet background and closes after speech");
                return data;
            }
            double Level(float[] data, int hz)
            {
                double x = 0, y = 0;
                for (int i = 7 * rate / 10; i < rate; i++)
                {
                    double phase = 2 * Math.PI * hz * i / rate;
                    x += data[i] * Math.Sin(phase);
                    y += data[i] * Math.Cos(phase);
                }
                return 20 * Math.Log10(2 * Math.Sqrt(x * x + y * y) / (0.3 * rate));
            }
            var clean = ProcessWith(p.Reduction);
            var reference = ProcessWith(0);
            double attenuation = Level(reference, 3790) - Level(clean, 3790);
            double change = Level(clean, 230) - Level(reference, 230);
            Console.WriteLine($"{voice.Studio} · {rate} Hz · background attenuation {attenuation:F2} dB · signal change {change:F2} dB");
            Check(attenuation > 8 && Math.Abs(change) < 1 && Level(clean, 230) > -25, "Reduce steady interference with gate open");

            double Residual(Profile profile)
            {
                var random = new Random(531);
                var data = new float[rate * 3];
                for (int i = 0; i < data.Length; i++)
                {
                    double phase = Math.Tau * 190 * i / rate;
                    double signal = i < rate / 2 ? 0 : 0.042 * Math.Sin(phase) + 0.015 * Math.Sin(3 * phase);
                    data[i] = (float)(signal + 0.0015 * (2 * random.NextDouble() - 1));
                }
                new Processor(profile).Process(data);
                // Subtract whole periods of the sustained signal to isolate non-periodic noise.
                double sum = 0;
                for (int i = 2 * rate; i < data.Length; ++i)
                    sum += Math.Pow(data[i] - data[i - rate / 10], 2);
                return 10 * Math.Log10(sum / rate);
            }
            double residual = Residual(p);
            double broadband = Residual(p with { Reduction = 0 }) - residual;
            Console.WriteLine($"{voice.Studio} · {rate} Hz · broadband attenuation {broadband:F2} dB");
            Check(broadband > 4, "Maintain noise reduction during sustained foreground");
            var baseline = voice.Build(new Profile { Rate = rate }, false);
            bool condenser = voice.Studio == StudioVoice.Condenser;
            Check(baseline.Makeup == 3 && baseline.Gate == (condenser ? -40 : -45) &&
                baseline.Reduction == (condenser ? 82 : 72), "Keep generic studio settings");
            baseline.Model.Source = source;
            double noiseDelta = residual - Residual(baseline);
            Console.WriteLine($"{source} · {rate} Hz · broadband output change {noiseDelta:F2} dB");
            Check(noiseDelta <= 0, $"{source} gain must not raise measured broadband background");
            foreach (int hum in new[] { 50, 60 })
            {
                float[] Render(Profile profile)
                {
                    var data = new float[rate];
                    for (int i = 0; i < rate; i++)
                    {
                        double t = Math.Tau * i / rate;
                        double signal = i < rate / 2 ? 0 : 0.036 * Math.Sin(140 * t) + 0.02 * Math.Sin(280 * t)
                            + 0.013 * Math.Sin(560 * t) + 0.008 * Math.Sin(1120 * t);
                        data[i] = (float)(signal + 0.002 * Math.Sin(3790 * t));
                    }
                    new Processor(profile with { Hum = hum }).Process(data);
                    return data;
                }
                var previous = Render(baseline);
                var current = Render(p);
                double Delta(int hz) => Level(current, hz) - Level(previous, hz);
                double Power(float[] data) => data.Skip(7 * rate / 10).Sum(x => x * x);
                double level = 10 * Math.Log10(Power(current) / Power(previous));
                double bass = Delta(140) - Delta(1120);
                Console.WriteLine($"{source} · {rate} Hz · De-Hum {hum} Hz · RMS {level:+0.00} dB · bass relative to mids {bass:+0.00} dB · interference {Delta(3790):F2} dB");
                Check(level is > 2.5 and < 5 && bass is > 2 and < 4 && Delta(3790) < -2,
                    $"{source} adds level and bass without amplifying steady bleed");
            }
        }
    }

    static void VerifySoyuz()
    {
        var target = Target.Soyuz017Tube;
        Check(Curves.Saturate(0, target) == 0 &&
            Math.Abs(Curves.Saturate(0.2, target) + Curves.Saturate(-0.2, target)) is > 0.005 and < 0.02,
            "Asymmetric coloration with silent zero");
        foreach (var rate in new[] { 44100, 48000 })
        foreach (var source in new[] { Source.FifineAM8, Source.QuadCast2 })
        {
            var voice = VoicePreset.Catalog.Single(x => x.Microphone == target && x.TunedFor == source);
            var p = voice.Build(new Profile { Rate = rate }, false);
            Check(p.Model.Mix == 100 && p.Boost == 100 && p.DeEss > 0 && p.Knee >= 6, "Studio dynamics");
            var chain = Curves.Chain(p.Model).Concat(p.Eq).ToArray();
            double Db(double hz) => 20 * Math.Log10(Curves.Response(chain, rate, hz).Magnitude);
            Console.WriteLine($"{source} · {rate} Hz · 30/140/360/3000/7400/12000 Hz · " +
                string.Join(" / ", new[] { 30, 140, 360, 3000, 7400, 12000 }.Select(f => $"{Db(f):F1}")) + " dB");
            Check(Db(30) < -10 && Db(140) is > 0 and < 3 && Db(360) < -0.5, "Rumble and low mids " + source);
            Check(Db(3000) > 0 && Db(7400) < Db(12000) && Db(12000) < 3, "Presence and smooth highs " + source);

            // Compare the UI's small-signal curve with the steady-state output of the full DSP chain.
            foreach (int hz in new[] { 30, 140, 360, 3000, 7400, 12000 })
            {
                var samples = new float[rate / 5];
                for (int i = 0; i < samples.Length; ++i)
                    samples[i] = (float)(0.001 * Math.Sin(2 * Math.PI * hz * i / rate));
                new Processor(p).Process(samples);
                double rms = Math.Sqrt(samples.Skip(rate / 10).Average(x => (double)x * x));
                double actual = 20 * Math.Log10(rms * Math.Sqrt(2) / 0.001) - p.Gain - p.Makeup;
                Check(Math.Abs(actual - Db(hz)) < 0.05, $"DSP/preview agreement {source} {rate} Hz at {hz} Hz");
            }
        }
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
        Check(panel.IsVisible && list.Items.Count == 9 && !back.IsEnabled, "Preset tab visible, no stale undo");
        var detected = SectionDefaults.InputSource(vm.Input?.Model);
        if (detected is Source.FifineAM8 or Source.QuadCast2)
            Check(vm.SelectedVoice.TunedFor == detected && !vm.OtherMicrophone, "Suggest the connected microphone");
        void Select(Target model, Source? source = null) =>
            list.SelectedItem = vm.VoicePresets.Single(x => !x.Clean && x.Microphone == model && x.TunedFor == source);
        var previous = JsonSerializer.Serialize(vm.P);
        Select(Target.SM7B);
        loud.IsChecked = true;
        await Task.Delay(100);
        Check(vm.VeryLoud && vm.VoicePreview.Model.Target == Target.SM7B && vm.VoicePreview.Gain == 30, "Loud preview");
        Check(previous == JsonSerializer.Serialize(vm.P) && vm.Muted && !vm.Live, "Browsing keeps current settings");
        Capture(window, "preset-preview");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.VoiceApplied && !apply.IsEnabled && back.IsEnabled && vm.P.Gain == 30, "Apply loud profile");
        foreach (var studio in vm.VoicePresets.Where(x => x.Clean))
        {
            list.SelectedItem = studio;
            await Task.Delay(80);
            Check(!loud.IsVisible && !vm.VeryLoud && vm.VoicePreview.Boost == 100 && apply.IsEnabled, "Studio preview");
            apply.Command.Execute(apply.CommandParameter);
            await Task.Delay(80);
            Check(vm.VoiceApplied && vm.CurrentVoice == studio.Name && vm.P.Model.Source == detected &&
                vm.P.Bypassed.SetEquals([Stage.Vst]) && vm.Muted && !vm.Live, "Applied studio preset");
            Capture(window, "studio-" + studio.Studio);
        }
        var savedStudio = new MainWindow(false, home) { ShowInTaskbar = false };
        var studioVm = (MainViewModel)savedStudio.DataContext;
        await studioVm.Initialize();
        studioVm.Page = (int)Section.Presets;
        Check(studioVm.VoiceApplied && studioVm.SelectedVoice == vm.SelectedVoice && studioVm.SelectedVoice.Clean
            && !studioVm.VeryLoud && studioVm.Muted && !studioVm.Live, "Recognize studio preset after restart");
        savedStudio.Quit();
        Select(Target.U87Ai);
        Check(!vm.VeryLoud && vm.VoicePreview.Gain == 11, "Studio application clears previous loud mode");
        Select(Target.Neutral);
        await Task.Delay(70);
        Check(!loud.IsEnabled && loud.IsChecked == true && apply.IsEnabled, "Standalone loud preset");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(70);
        Check(vm.P.Model.Target == Target.Neutral && vm.P.Bypassed.Contains(Stage.Gate), "Dry loud output");
        Select(Target.C800G);
        loud.IsChecked = false;
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.P.Model.Target == Target.C800G && vm.P.Gain == 10 && vm.Muted && vm.Lights == Lighting.Spectrum, "Switch without changing local settings");
        Select(Target.Soyuz017Tube, Source.FifineAM8);
        await Task.Delay(70);
        Check(vm.VoicePreview.Model.Source == Source.FifineAM8 && !vm.VeryLoud && vm.P.Model.Target == Target.C800G, "Preview AM8");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.VoiceApplied && vm.CurrentVoice.Contains("AM8"), "AM8 voice active");
        Capture(window, "soyuz-am8");
        Select(Target.Soyuz017Tube, Source.QuadCast2);
        await Task.Delay(70);
        Check(vm.VoicePreview.Model.Source == Source.QuadCast2 && apply.IsEnabled &&
            vm.OtherMicrophone == (detected is not (Source.QuadCast2 or Source.Neutral)), "Preview QuadCast 2 from AM8");
        apply.Command.Execute(apply.CommandParameter);
        await Task.Delay(100);
        Check(vm.VoiceApplied && vm.CurrentVoice.Contains("QuadCast 2") && vm.Muted && !vm.Live, "QuadCast 2 voice active");
        window.Width = window.MinWidth;
        await Task.Delay(150);
        Capture(window, "preset-narrow");
        Check(apply.IsVisible && apply.ActualWidth >= 120, "Compact preset layout");
        Select(Target.SM7B);
        Check(detected == Source.Neutral || vm.VoicePreview.Model.Source == detected, "Resume physical mic correction");
        Select(Target.Soyuz017Tube, Source.QuadCast2);

        vm.SaveNow();
        var third = new MainWindow(false, home) { ShowInTaskbar = false };
        var restart = (MainViewModel)third.DataContext;
        await restart.Initialize();
        restart.Page = (int)Section.Presets;
        Check(restart.VoiceApplied && restart.SelectedVoice.Microphone == Target.Soyuz017Tube &&
            restart.SelectedVoice.TunedFor == Source.QuadCast2, "Active input-specific preset detected on restart");
        await restart.Run("resetSection");
        Check(JsonSerializer.Serialize(restart.P) == previous && restart.Muted, "Restore original sound after several presets and restart");
        await restart.Run("resetSection");
        Check(restart.VoiceApplied && restart.P.Model.Target == Target.Soyuz017Tube &&
            restart.P.Model.Source == Source.QuadCast2, "Undo restore");
        third.Quit();
        back.Command.Execute(back.CommandParameter);
        Check(JsonSerializer.Serialize(vm.P) == previous && vm.Muted, "Return to original sound via button");
    }
}
