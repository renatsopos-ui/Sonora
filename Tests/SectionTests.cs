using System.Text.Json;
using System.Windows.Controls;
using Core.Audio;
using Core.Hardware;
using UI.WPF;
using UI.WPF.ViewModels;

namespace Tests;

static partial class Program
{
    static void VerifySectionDefaults()
    {
        var input = new Profile
        {
            Gain = 4, Boost = 152, Ceiling = -4, Rate = 44100, Exclusive = true, Lights = Lighting.Static,
            Hum = 60, Reduction = 17, Gate = -33, GateAttack = 23, GateRelease = 67, Hold = 74,
            Sibilance = -41, DeEss = 18, Threshold = -11, Ratio = 5, Attack = 14, Release = 15, Knee = 4, Makeup = 12,
            Plugins = [new("example.vst3", "abc", true, [5])],
            Model = new() { Target = Target.C800G, Mix = 23, Flat = true, Custom = [new(Filter.LowShelf, 200, 1, 2)] },
            Bypassed = [Stage.Preamp, Stage.Gate, Stage.DeEsser, Stage.Equalizer, Stage.Compressor, Stage.Vst]
        };
        Array.Reverse(input.Order);
        Array.Fill(input.Eq, new Band(Filter.HighPass, 123, 0.6, 8));
        string original = JsonSerializer.Serialize(input);
        var defaults = SectionDefaults.ForInput(Microphone.FifineAM8);
        var cases = new (Section Section, string Fields, Stage[] Stages)[]
        {
            (Section.Studio, "Gain Boost Ceiling", [Stage.Preamp]),
            (Section.Equalizer, "Eq", [Stage.Equalizer]),
            (Section.Dynamics, "Hum Reduction Gate GateAttack GateRelease Hold Sibilance DeEss Threshold Ratio Attack Release Knee Makeup",
                [Stage.Hum, Stage.Denoise, Stage.Gate, Stage.DeEsser, Stage.Compressor]),
            (Section.Plugins, "Plugins", [Stage.Vst]),
            (Section.Modeling, "Model", [Stage.Modeling]),
            (Section.Settings, "Rate Exclusive Lights", [])
        };
        foreach (var (section, fields, stages) in cases)
        {
            var next = SectionDefaults.Reset(input, section, Microphone.FifineAM8);
            next.Validate();
            var owned = fields.Split(' ');
            foreach (var property in typeof(Profile).GetProperties())
            {
                if (property.Name == nameof(Profile.Bypassed)) continue;
                var source = owned.Contains(property.Name) ? defaults : input;
                Check(JsonSerializer.Serialize(property.GetValue(next)) == JsonSerializer.Serialize(property.GetValue(source)),
                    $"{section} · {property.Name}");
            }
            foreach (var stage in Enum.GetValues<Stage>())
                Check(next.Bypassed.Contains(stage) == (stages.Contains(stage) ? defaults : input).Bypassed.Contains(stage),
                    $"{section} · {stage} switch");
            Check(JsonSerializer.Serialize(input) == original, "Reset mutated undo data");
        }
        Check(SectionDefaults.ForInput(null).Model.Source == Source.Neutral, "Default offline input");
        Check(SectionDefaults.ForInput(Microphone.QuadCast2).Model.Source == Source.QuadCast2, "Default QuadCast 2");
        Check(defaults.Model.Source == Source.FifineAM8, "Default AM8");
    }

    static async Task VerifyResetButtons(MainWindow window, MainViewModel vm)
    {
        var button = (Button)window.FindName("SectionReset");
        async Task Press()
        {
            Check(button.IsVisible && button.IsEnabled && button.ActualWidth >= 150 && button.CommandParameter as string == "resetSection",
                "Section reset visible and bound on " + vm.Caption);
            button.Command.Execute(button.CommandParameter);
            await Task.Delay(70);
        }

        vm.Muted = true;
        vm.Monitor = true;
        vm.Preamp[1].Value = 134;
        vm.Eq[0].Gain.Value = 7;
        vm.Dynamics[1].Controls[0].Value = -32;
        vm.Target = Target.U87Ai;
        vm.Rate = 44100;
        vm.Exclusive = true;
        vm.Lights = Lighting.Static;
        await vm.Run("custom");
        var fx = LegacyFixture.Attach(vm.P, vm.Rack);
        fx.Load(BitConverter.GetBytes(0.25f));
        vm.Rack.Save(vm.P);
        var oldInput = vm.Input;
        var oldBridge = vm.Bridge;
        string original = JsonSerializer.Serialize(vm.P);
        for (int page = 0; page < vm.Menu.Length; page++)
        {
            if (page == (int)Section.Presets) continue;
            vm.Page = page;
            await Task.Delay(80);
            await Press();
            Check(vm.ResetLabel == "Отменить сброс", "Undo not available on " + vm.Caption + " · " + vm.Status);
            Check(vm.Muted && !vm.Live && vm.Input == oldInput && vm.Bridge == oldBridge, "Routing and mute");
            Check(vm.Monitor == (page != 0), "Studio monitoring isolation");
            Check(vm.Rack.At(0) == (page is (int)Section.Plugins or (int)Section.Settings ? null : fx), "VST isolation");
            switch (page)
            {
                case 0: Check(vm.Preamp[1].Value == 100, "Boost UI"); break;
                case 1: Check(vm.Eq[0].Gain.Value == 0, "EQ UI"); break;
                case 2: Check(vm.Dynamics[1].Controls[0].Value == -55, "Gate UI"); break;
                case 3: Check(vm.Plugins.Length == 0 && vm.Files.Length == 0, "VST UI"); break;
                case 4: Check(vm.Target == Target.SM7B && vm.Custom.Length == 0, "Model UI"); break;
                case (int)Section.Settings: Check(vm.Rate == 48000 && !vm.Exclusive && vm.Lights == Lighting.Rainbow, "Settings UI"); break;
            }
            Check(JsonSerializer.Serialize(Presets.Read(vm.ProfilePath)) == JsonSerializer.Serialize(vm.P), "Reset persistence");
            if (page == 1) Capture(window, "section-reset");
            await Press();
            Check(vm.ResetLabel == "Сбросить раздел" && vm.Monitor && JsonSerializer.Serialize(vm.P) == original,
                "Undo reset on " + vm.Caption);
            float[] sample = [1];
            vm.Rack.Process(sample);
            Check(vm.Rack.At(0) == fx && sample[0] == 0.25f, "Undo keeps native effect and parameters");
            Check(JsonSerializer.Serialize(Presets.Read(vm.ProfilePath)) == original, "Undo persistence");
        }

        var oldWidth = window.Width;
        window.Width = window.MinWidth;
        vm.Page = 2;
        await Task.Delay(130);
        Check(button.IsVisible && button.ActualWidth >= 150 && button.ActualHeight >= 30, "Narrow layout");
        Capture(window, "narrow-reset");
        window.Width = oldWidth;

        vm.Page = 1;
        await Press();
        vm.Eq[2].Gain.Value = 2;
        Check(vm.ResetLabel == "Сбросить раздел", "Editing cancels undo");
        await Press();
        Check(vm.Eq[2].Gain.Value == 0, "New reset after edit");
        vm.Page = 3;
        Check(vm.ResetLabel == "Сбросить раздел", "Undo cannot cross pages");
        await Press();
        vm.Page = 4;
        try { fx.Process(new float[1]); Check(false, "VST retained after committed reset"); }
        catch (ObjectDisposedException) { checks++; }
        foreach (var page in new[] { 4, (int)Section.Settings, 2, 0 })
        {
            vm.Page = page;
            await Press();
        }
        vm.Muted = false;
        Check(!vm.Monitor && vm.P.Plugins.Count == 0 && vm.Preamp[1].Value == 100, "Independent section resets");
    }
}
