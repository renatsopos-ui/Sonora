using System.IO;
using Core.Audio;
using Core.Audio.DSP.MicEmulation;

namespace UI.WPF.ViewModels;

public sealed partial class MainViewModel
{
    string BeforePresetPath => Path.ChangeExtension(ProfilePath, ".before-preset.json");
    bool OnPresets => Page == (int)Section.Presets;
    static readonly VoicePreset DefaultVoice = VoicePreset.Catalog.First(x => x.TunedFor == null);
    VoicePreset selectedVoice = DefaultVoice;
    bool loud;
    bool hasPreviousVoice;
    public IReadOnlyList<VoicePreset> VoicePresets => VoicePreset.Catalog;
    public VoicePreset SelectedVoice
    {
        get => selectedVoice;
        set
        {
            if (value == null || value == selectedVoice) return;
            selectedVoice = value;
            Notify(); Notify(nameof(AllowLoudToggle)); Notify(nameof(VeryLoud));
            PreviewVoice();
        }
    }

    public bool AllowLoudToggle => !SelectedVoice.OnlyLoud;
    public bool VeryLoud
    {
        get => SelectedVoice.OnlyLoud || loud;
        set
        {
            if (!AllowLoudToggle || value == loud) return;
            loud = value;
            Notify();
            PreviewVoice();
        }
    }

    public Profile VoicePreview { get; private set; } = DefaultVoice.Build(new(), false);
    public string CurrentVoice { get; private set; } = "Свой звук";
    public bool VoiceApplied { get; private set; }
    public string ApplyLabel => VoiceApplied ? "Применено" : "Применить";
    public bool CanApplyVoice => ready && Idle && !VoiceApplied;
    public string LoudNote => VeryLoud ? "Фон тоже станет громче. Сначала убавьте громкость наушников."
        : "В режиме «Очень громкий» усиление составит +30 дБ, Boost — 180%.";

    VoicePreset? MatchVoice()
    {
        var voice = VoicePresets.FirstOrDefault(x => x.Microphone == P.Model.Target &&
            (x.TunedFor == null || x.TunedFor == P.Model.Source));
        return voice != null && VoicePreset.SameSound(P, voice.Build(P, P.Boost > 100)) ? voice : null;
    }

    Source InputSource => SectionDefaults.InputSource(input?.Model);
    public bool OtherMicrophone => SelectedVoice.TunedFor is Source source &&
        InputSource != Source.Neutral && source != InputSource;

    Profile BuildSelectedVoice(VoicePreset? active)
    {
        // A device-specific audition must not carry its correction over to a general preset.
        var current = P;
        if (SelectedVoice.TunedFor == null && active?.TunedFor != null && InputSource != Source.Neutral)
            current = P with { Model = P.Model with { Source = InputSource } };
        return SelectedVoice.Build(current, VeryLoud);
    }

    void PreviewVoice(bool selectActive = false)
    {
        var active = MatchVoice();
        if (selectActive)
        {
            selectedVoice = active ?? VoicePresets.FirstOrDefault(x => x.TunedFor == InputSource) ?? DefaultVoice;
            loud = active != null && !active.OnlyLoud && P.Boost > 100;
            hasPreviousVoice = File.Exists(BeforePresetPath);
            Notify(nameof(SelectedVoice)); Notify(nameof(VeryLoud)); Notify(nameof(AllowLoudToggle));
        }
        CurrentVoice = active == null ? "Свой звук" : active.Name +
            (!active.OnlyLoud && P.Boost > 100 ? " · очень громкий" : "");
        VoicePreview = BuildSelectedVoice(active);
        VoiceApplied = VoicePreset.SameSound(P, VoicePreview);
        Notify(nameof(OtherMicrophone));
        Notify(nameof(VoicePreview)); Notify(nameof(CurrentVoice)); Notify(nameof(VoiceApplied));
        Notify(nameof(ApplyLabel)); Notify(nameof(CanApplyVoice)); Notify(nameof(LoudNote)); Notify(nameof(CanReset));
    }

    void ApplyVoice()
    {
        if (!ready || !OnPresets) return;
        var active = MatchVoice();
        var next = BuildSelectedVoice(active);
        if (VoicePreset.SameSound(P, next)) return;
        if (VeryLoud && Monitor && !dialogs.Confirm("Включён мониторинг. Убавьте громкость наушников. Применить очень громкий пресет?"))
            return;

        // A series of auditions shares one backup. Keep the rack and local routing outside it.
        if (active == null || !File.Exists(BeforePresetPath))
            Presets.Write(BeforePresetPath, P with { Plugins = [] });
        hasPreviousVoice = true;
        P = next;
        Rebuild(true);
        Status = CurrentVoice + " · без шумоподавления · лимитер −1 дБ";
        SaveNow(false);
    }

    Profile RestoreVoice()
    {
        var previous = Presets.Read(BeforePresetPath);
        return previous with { Rate = P.Rate, Exclusive = P.Exclusive, Lights = P.Lights, Plugins = P.Plugins };
    }
}
