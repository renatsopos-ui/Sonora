using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Core.Audio;
using Core.Audio.DSP;
using Core.Audio.DSP.MicEmulation;
using Core.Graphics;
using Core.Hardware;
using Core.VST;
using UI.WPF;
using UI.WPF.ViewModels;

namespace Tests;

static partial class Program
{
    static int checks;
    static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
        checks++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Verify();
            VerifySectionDefaults();
            VerifyVoices();
            VerifyIsolation();
            VerifyUpdates().GetAwaiter().GetResult();
            if (args.Contains("--exclusive-cable")) CheckCableOutput();
            if (args.Contains("--check-isolation")) Task.Run(LoopbackTest.Verify).GetAwaiter().GetResult();
            if (args.Contains("--verify-setup")) VerifySetup().GetAwaiter().GetResult();
            if (args.Contains("--verify-release")) VerifyPublishedRelease().GetAwaiter().GetResult();
            if (args.Contains("--driver-check")) VerifyCable();
            if (Array.IndexOf(args, "--deck-check") is int index && index >= 0) VerifyDeck(args[index + 1]);
            if (args.Contains("--devices")) Endpoints();
            if (args.Contains("--probe"))
            {
                var devices = Devices.Scan(false);
                foreach (var input in devices.Inputs)
                    foreach (var rate in new[] { 48000, 44100 })
                        Console.WriteLine(LiveEngine.Probe(input.Id, devices.Outputs.FirstOrDefault()?.Id, rate));
            }
            if (args.Contains("--ui") || args.Contains("--models")) Windows(args.Contains("--models") && !args.Contains("--ui"));
            Console.WriteLine($"PASS · {checks} checks");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void Verify()
    {
        var p = new Profile { Bypassed = Enum.GetValues<Stage>().ToHashSet() };
        var dsp = new Processor(p);
        float[] sample = [-1, float.NaN, 0.22f, float.PositiveInfinity, 1];
        dsp.Process(sample);
        Check(sample.All(v => float.IsFinite(v) && Math.Abs(v) < 0.892), "Brickwall / finite");
        Check(sample[1] == 0 && sample[3] == 0, "Invalid samples");
        p.Bypassed.Remove(Stage.Preamp); p.Boost = 0; dsp.Update(p);
        dsp.Process(sample); Check(sample.All(x => x == 0), "Zero boost");
        p.Boost = 200;
        var boost = new Processor(p);
        sample = [0.1f, 0.2f, 0.3f]; boost.Process(sample); Check(Math.Abs(sample[2] - 0.6) < 1e-5, "Boost 200");
        var analyzer = new Analyzer();
        var input = Enumerable.Range(0, 2048).Select(i => (float)(0.25 * Math.Cos(i * Math.Tau * 40 / 2048))).ToArray();
        analyzer.Push(input); analyzer.Snapshot();
        Check(Array.IndexOf(analyzer.Spectrum, analyzer.Spectrum.Max()) == 40, "FFT bin");
        Check(Math.Abs(analyzer.Spectrum[40] + 12.04) < 0.1, "FFT level");
        p.Bypassed.Add(Stage.Preamp); p.Bypassed.Remove(Stage.Denoise); p.Reduction = 0;
        var delayed = input.ToArray(); new Processor(p).Process(delayed);
        Check(delayed.Skip(256).Zip(input, (a, b) => Math.Abs(a - b)).Max() < 0.0001, "OLA reconstruction");
        foreach (int rate in new[] { 44100, 48000 })
        {
            var b = Biquad.Create(new(Filter.Bell, 2500, 1.3, 6), rate);
            Check(Math.Abs(20 * Math.Log10(b.Response(2500, rate).Magnitude) - 6) < 0.001, "Bell at center");
            foreach (Target target in Enum.GetValues<Target>())
                foreach (Source source in Enum.GetValues<Source>())
                {
                    var full = new Profile { Rate = rate, Bypassed = [], Model = new() { Target = target, Source = source, Distance = 5, Mix = 100 } };
                    if (target != Target.Neutral) Check(Curves.Studio(full.Model).Length is >= 12 and <= 16, "Model filter count");
                    var process = new Processor(full);
                    var stream = new float[257];
                    double energy = 0;
                    for (int n = 0; n < 36; n++)
                    {
                        for (int i = 0; i < stream.Length; i++) stream[i] = input[(n * stream.Length + i) % input.Length];
                        process.Process(stream);
                        energy += stream.Sum(x => x * x);
                    }
                    Check(energy > 0 && double.IsFinite(energy) && process.Peak <= 0.892, "DSP stability " + target);
                }
        }
        p = new Profile { Bypassed = [] };
        dsp = new Processor(p);
        float[] scratch = new float[480];
        for (int i = 0; i < 200; i++) { input.AsSpan(0, 480).CopyTo(scratch); dsp.Process(scratch); }
        var sw = Stopwatch.StartNew();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { input.AsSpan(0, 480).CopyTo(scratch); dsp.Process(scratch); }
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        sw.Stop();
        Console.WriteLine($"DSP · 1000 × 480 frames · {sw.Elapsed.TotalMilliseconds:F1} ms · {bytes} B allocated");
        Check(bytes == 0, "Audio callback allocated");
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            p.Model.Custom = Curves.Studio(p.Model);
            p.Plugins.Add(new("abc.vst3", "TEST", true, [1, 2, 3]));
            Array.Reverse(p.Order); Presets.Write(file, p);
            var copy = Presets.Read(file);
            Check(copy.Model.Custom.SequenceEqual(p.Model.Custom) && copy.Order.SequenceEqual(p.Order) &&
                copy.Plugins[0].State.SequenceEqual(p.Plugins[0].State), "JSON round trip");
            foreach (string invalid in new[]{"null","[]","{\"Rate\":96000}","{\"Model\":null}","{\"Eq\":[]}",
                "{\"Plugins\":[null]}","{\"Threshold\":1e300}","{\"Order\":[\"Vst\",\"Vst\"]}"})
            {
                File.WriteAllText(file, invalid);
                try { Presets.Read(file); Check(false, "Bad profile accepted"); }
                catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException) { checks++; }
            }
        }
        finally { File.Delete(file); }
        Check(Devices.Recognize("HyperX QuadCast 2") == Microphone.QuadCast2, "QuadCast 2");
        Check(Devices.Recognize("HyperX QuadCast 2 S") == Microphone.QuadCast2, "QuadCast 2 S");
        Check(Devices.Recognize("FIFINE AM8") == Microphone.FifineAM8, "AM8");
        Check(Devices.Recognize("fifine Microphone VID_3142&PID_A010") == Microphone.FifineAM8, "AM8 USB");
        Check(Devices.Recognize("VID_3142&PID_0088") == Microphone.Studio, "Ambiguous vendor");
        Check(Devices.IsBridge("CABLE Input (VB-Audio Virtual Cable)") && !Devices.IsBridge("NVIDIA Virtual Audio Device"), "Endpoint detection");
        using var rack = new EffectRack();
        rack.Process(scratch);
        Check(rack.At(0) == null, "Empty VST");
        Check(LegacyFixture.RoundTrip(false), "VST2 stereo and parameter recall");
        Check(LegacyFixture.RoundTrip(true), "VST2 stereo and chunk recall");
        using var streamState = new MemoryStream();
        const string classId = "00112233445566778899AABBCCDDEEFF";
        NAudio.Vst3.Vst3Preset.Write(streamState, classId, [2, 4, 8], [9, 3]);
        streamState.Position = 0;
        var state = NAudio.Vst3.Vst3Preset.Read(streamState);
        Check(state.ClassId == classId && state.ComponentState.SequenceEqual(new byte[] { 2, 4, 8 }) &&
            state.ControllerState!.SequenceEqual(new byte[] { 9, 3 }), "VST3 component/controller");
    }

    static void VerifyCable()
    {
        Check(CableInstaller.Available, "Pack 46 missing from output");
        string folder;
        using (var verified = CableInstaller.Prepare(CableInstaller.Package))
        {
            folder = verified.Folder;
            Check(File.Exists(verified.Setup), "x64 setup was not extracted");
            Check(File.Exists(Path.Combine(folder, "vbMmeCable64_win10.inf")), "Driver INF missing");
            Check(File.Exists(Path.Combine(folder, "readme.txt")), "Original license missing");
            Console.WriteLine("VB-CABLE Pack 46 · archive SHA-256, setup, SYS and CAT verified without execution");
        }
        Check(!Directory.Exists(folder), "VB-CABLE staging was not cleaned up");
        var copy = Path.GetTempFileName();
        try
        {
            byte[] data = File.ReadAllBytes(CableInstaller.Package);
            data[data.Length / 2] ^= 1;
            File.WriteAllBytes(copy, data);
            try
            {
                using var invalid = CableInstaller.Prepare(copy);
                Check(false, "Altered archive accepted");
            }
            catch (InvalidDataException) { checks++; }
        }
        finally { File.Delete(copy); }
        Check(Devices.IsCableInput(new Endpoint("1", "CABLE Input (VB-Audio Virtual Cable)", true, Microphone.Studio, 48000)), "Cable identification");
        Check(!Devices.IsCableInput(new Endpoint("2", "CABLE In 16 Ch (VB-Audio Virtual Cable)", true, Microphone.Studio, 48000)), "Multichannel selection");
    }

    static void VerifyDeck(string node)
    {
        string pipe = "Sonora.Tests." + Guid.NewGuid().ToString("N");
        int toggles = 0;
        using var bridge = new DeckBridge(toggle =>
        {
            if (toggle) Interlocked.Increment(ref toggles);
            return Task.FromResult((byte)(toggles % 2));
        }, pipe);
        var start = new ProcessStartInfo(node)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(Path.GetFullPath("Tests/deck-check.js"));
        start.ArgumentList.Add(pipe);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(16000))
        {
            process.Kill();
            throw new TimeoutException("Control Deck did not respond.");
        }
        Console.Write(output.Result);
        Check(process.ExitCode == 0, "Control Deck protocol " + errors.Result);
        Check(toggles == 2, "One toggle per key press");
    }

    static void Endpoints()
    {
        var list = Devices.Scan();
        Console.WriteLine($"WASAPI · inputs {list.Inputs.Length}, outputs {list.Outputs.Length}, bridges {list.Bridges.Length}");
        foreach (var item in list.Inputs) Console.WriteLine($"{item.Name} · {item.Model} · {item.Rate} Hz");
        for (int i = 0; i < 5; i++) Devices.Scan(false);
        int start = Handles();
        for (int i = 0; i < 25; i++) Devices.Scan(false);
        Console.WriteLine($"WASAPI enumeration handle delta {Handles() - start}");
    }
    static int Handles()
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using var process = Process.GetCurrentProcess();
        return process.HandleCount;
    }

    static void Capture(FrameworkElement element, string name)
    {
        var target = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(target));
        using var output = File.Create(Path.Combine("artifacts", name + ".png")); encoder.Save(output);
    }
    static void Windows(bool modelsOnly)
    {
        Directory.CreateDirectory("artifacts");
        var app = new App(); app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Exception? error = null;
        var trace = new StringWriter();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(trace));
        app.Startup += async (_, _) =>
        {
            try
            {
                if (modelsOnly) { await CheckModels(); return; }
                string home = Path.GetFullPath(Path.Combine("artifacts", "test-profiles", Guid.NewGuid().ToString("N")));
                var window = new MainWindow(false, home) { ShowInTaskbar = false };
                window.Show();
                var vm = (MainViewModel)window.DataContext;
                await vm.Initialize();
                await vm.Run("close");
                Console.WriteLine($"Startup · {vm.DeviceTag} · {vm.Status}");
                vm.AutoStart = true;
                Check(vm.AutoStart && File.Exists(Path.Combine(home, "Startup", "Sonora.lnk")), "Startup shortcut");
                vm.AutoStart = false;
                Check(!vm.AutoStart && !File.Exists(Path.Combine(home, "Startup", "Sonora.lnk")), "Startup removal");
                var first = vm.Modules[0].Stage;
                vm.Move(vm.Modules[0], vm.Modules[3]); Check(vm.P.Order[3] == first, "Stage reorder");
                await VerifyResetButtons(window, vm);
                await vm.Run("test");
                await Task.Delay(750);
                for (int i = 0; i < vm.Menu.Length; i++)
                {
                    vm.Page = i;
                    if (i == 4) await vm.Run("custom");
                    await Task.Delay(140);
                    Check(((TabControl)window.FindName("Tabs")).SelectedIndex == i, "Page " + i);
                    Capture(window, "page" + i);
                }
                vm.Overlay = true;
                var buttonUpdate = (Button)window.FindName("UpdateButton");
                var isolation = (CheckBox)window.FindName("CableIsolation");
                Check(buttonUpdate.IsVisible && buttonUpdate.IsEnabled && isolation.IsChecked == true,
                    "Update button and isolation enabled by default");
                isolation.IsChecked = false;
                Check(!vm.IsolateBridge && vm.SharingHint.Contains("микшер"), "Explicit shared-mode compatibility switch");
                await Task.Delay(100); Capture(window, "setup");
                var button = (Button)window.FindName("SetupInstall");
                Check(button.IsVisible == vm.CanInstall, "Missing package action visibility");
                if (!vm.HasMsi && CableInstaller.Available)
                    Check(button.Content.ToString()!.Contains("VB-CABLE"), "VB-CABLE setup label");
                vm.Overlay = false;
                vm.Preamp[1].Value = 146;
                vm.Lights = Lighting.Spectrum;
                await Task.Delay(1150);
                Check(Presets.Read(vm.ProfilePath).Boost == 146, "Autosave");
                window.Close();
                Check(!window.IsVisible && window.IsLoaded, "Close should hide to tray");
                window.Restore();
                Check(window.IsVisible, "Tray restore");
                vm.Muted = true;
                vm.Preamp[1].Value = 158;
                window.EndSession();
                Check(Presets.Read(vm.ProfilePath).Boost == 158, "Windows session ending");
                window.Quit();
                Check(Presets.Read(vm.ProfilePath).Order[3] == first, "Device persistence");
                var second = new MainWindow(false, home);
                second.StartInTray();
                var restored = (MainViewModel)second.DataContext;
                await restored.Initialize();
                Check(!second.IsVisible && !restored.Live, "Startup in tray without capture");
                Check(!restored.IsolateBridge, "Cable mode persisted");
                restored.IsolateBridge = true;
                Check(!restored.UpdateReady, "Do not restart with unsaved changes");
                Check(restored.P.Boost == 158 && restored.Muted && restored.Lights == Lighting.Spectrum
                    && restored.Input?.Id == vm.Input?.Id && !restored.Overlay, "Restart preferences");
                await VerifyVoiceButtons(second, restored, home);
                second.Quit();
                await CheckModels();
                PresentationTraceSources.DataBindingSource.Flush();
                Check(trace.ToString().Length == 0, trace.ToString());
            }
            catch (Exception e) { error = e; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (error != null) throw new Exception("WPF verification", error);
    }

    static async Task CheckModels()
    {
        using var scene = new StudioScene(Microphone.Studio);
        var sample = new Window { Width = 560, Height = 480, Content = scene.View, ShowInTaskbar = false };
        sample.Show();
        await Task.Delay(350);
        var camera = scene.View.Camera;
        var restoreView = scene.ResetCamera();
        Check(scene.View.Camera != camera, "Restore studio view");
        restoreView();
        Check(scene.View.Camera == camera, "Undo studio view reset");
        for (int pass = 0; pass < 5; pass++)
        {
            int start = Handles();
            foreach (var type in Enum.GetValues<Microphone>())
            {
                scene.Select(type);
                if (type is Microphone.FifineAM8 or Microphone.QuadCast2)
                    VerifyModel(scene, type);
                scene.Update(pass == 0 ? Lighting.Static : Lighting.Rainbow, false, 0.2f, []);
                await Task.Delay(pass == 0 ? 650 : 100);
                Check(scene.View.RenderException == null, "DX error " + scene.View.RenderException);
                if (pass == 0) Capture(sample, type.ToString());
                if (pass == 0 && type is (Microphone.FifineAM8 or Microphone.QuadCast2))
                {
                    var original = scene.View.Camera;
                    scene.View.Camera = new HelixToolkit.Wpf.SharpDX.PerspectiveCamera
                    {
                        Position = new(-5.4, 3.8, -5.3), LookDirection = new(5.4, -3.8, 5.3),
                        UpDirection = new(0, 1, 0), FieldOfView = 36
                    };
                    scene.Update(Lighting.VU, false, 1, []);
                    await Task.Delay(350);
                    Capture(sample, type + "-angle");
                    scene.View.Camera = original;
                    scene.Update(Lighting.Static, true, 0, []);
                    await Task.Delay(300);
                    Capture(sample, type + "-mute");
                }
            }
            await Task.Delay(200);
            Console.WriteLine($"DX handle delta after 4 scenes (pass {pass}) {Handles() - start}");
        }
        sample.Content = null; sample.Close();
    }

    static void VerifyModel(StudioScene scene, Microphone type)
    {
        var meshes = scene.View.Items.OfType<HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D>().ToArray();
        var materials = meshes.Select(m => (HelixToolkit.Wpf.SharpDX.PBRMaterial)m.Material!).ToArray();
        bool am8 = type == Microphone.FifineAM8;
        Check(!scene.View.Items.OfType<HelixToolkit.Wpf.SharpDX.PostEffectBloom>().Single().IsRendering,
            "Disable bloom on detailed microphone materials");
        Check(meshes.Length == 16 && meshes.Sum(m => m.Geometry!.Indices!.Count) == 3 * (am8 ? 211480 : 606437), "GLB triangle count");
        Check(materials.Count(m => m.NormalMap != null) == 2 && materials.Count(m => m.EmissiveMap != null) == 1
            && materials.Count(m => m.AlbedoMap != null) == (am8 ? 1 : 0), "GLB texture bindings");
        var led = materials.Single(m => m.EmissiveMap != null);
        scene.Update(Lighting.Static, false, 0, []);
        var lit = led.EmissiveColor;
        Check(lit.Red is > 0 and < 1 && (am8 ? lit.Blue == lit.Red : lit.Blue < 0.1), "Original diffuser colors");
        scene.Update(Lighting.Static, true, 1, []);
        Check(led.EmissiveColor.Red == 0 && led.EmissiveColor.Blue == 0, "Mute switches off the diffuser");
        scene.Update(Lighting.VU, false, 0.1f, []);
        Check(led.EmissiveColor.Red > 0 && led.EmissiveColor.Red < lit.Red, "VU lighting");
        scene.Update(Lighting.Spectrum, false, 1, [0f, 0f, 0f]);
        Check(led.EmissiveColor.Red == lit.Red, "Spectrum at full scale");
    }
}
