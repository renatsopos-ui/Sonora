using System.IO;
using System.Security.Cryptography;
using System.Text;
using Core.Audio;
using Core.Audio.DSP;
using Core.Audio.DSP.MicEmulation;
using Core.Hardware;
using Core.VST;

namespace UI.WPF.ViewModels;

public sealed partial class MainViewModel : Observable, IDisposable
{
    readonly IDialogs dialogs;
    readonly string root;
    readonly LoginStartup login;
    string SettingsPath => Path.Combine(root, "devices.json");
    LocalSettings preferences = new();
    bool ready, autoStart;
    long saveDue;
    readonly Analyzer test = new();
    LiveEngine? live;
    Endpoint? input, output, bridge;
    bool monitor, muted, overlay, busy, disposed;
    int page;
    string status = "Ищу аудиоустройства…";
    string? selectedFile;
    public EffectRack Rack { get; } = new();
    public Profile P { get; private set; } = new();
    public Analyzer Analyzer => live?.Analyzer ?? test;
    public Devices Devices { get; private set; } = new([], [], []);
    public Navigation[] Menu { get; } = [
        new("\uE80F","Студия","Обзор сигнала", "Вернуть усиление, лимитер и ракурс 3D. Выключить мониторинг."),
        new("\uE9D9","Эквалайзер","Эквалайзер и спектр", "Включить эквалайзер и вернуть все 10 полос к ровной АЧХ."),
        new("\uE9E9","Динамика","Динамика и шумоподавление", "Вернуть параметры и переключатели очистки, гейта и компрессора."),
        new("\uE74C","VST-плагины","Цепочка VST", "Очистить цепочку VST и результаты поиска. Файлы останутся на диске."),
        new("\uE720","Эмуляция","Моделирование микрофона", "Вернуть исходную модель, убрать свою кривую и выключить Modeling."),
        new("\uE8F1","Пресеты","Пресеты", "Вернуть свой звук до применения пресетов для этого микрофона."),
        new("\uE713","Настройки","Профили и настройки", "Вернуть 48 кГц, Shared и подсветку Rainbow. Устройства и автозапуск сохранятся.")
    ];
    public int Page
    {
        get => page;
        set
        {
            if (value < 0 || value >= Menu.Length || page == value) return;
            page = value;
            ForgetReset();
            if (OnPresets) PreviewVoice(true);
            Notify(); Notify(nameof(Caption)); NotifyReset(); Notify(nameof(CanReset));
        }
    }
    public string Caption => Menu[Page].Caption;
    internal Func<Action?>? ResetCamera { get; init; }
    sealed record ResetPoint(Profile Profile, bool Monitor, string[] Files, string? Selection,
        EffectRack.Suspension? Effects, Action? RestoreCamera);
    ResetPoint? undo;
    public string ResetLabel => undo != null ? "Отменить сброс" : OnPresets ? "Вернуть свой звук" : "Сбросить раздел";
    public string ResetIcon => undo == null ? "\uE72C" : "\uE7A7";
    public string ResetHint => undo == null ? Menu[Page].ResetHint :
        "Вернуть значения до сброса. Отмена доступна до следующего изменения или перехода в другой раздел.";
    public bool CanReset => Idle && ready && (!OnPresets || hasPreviousVoice);
    public Command Action { get; }
    public string Status { get => status; set { status = value; Notify(); } }
    public bool Overlay { get => overlay; set { overlay = value; Notify(); } }
    public bool Idle => !busy;
    public bool Live => live != null;
    public string StartText => Live ? "■  Остановить" : "▶  Начать эфир";
    public string MuteText => Muted ? "Включить звук" : "Mute";
    public string State => Live ? Muted ? "MUTED" : Bridge != null ? IsolateBridge ? "LIVE · CABLE EXCLUSIVE" : "LIVE · CABLE SHARED" : Monitor ? "MONITOR" : "ANALYSIS" : "STANDBY";
    public bool Muted { get => muted; set { muted = value; if (live != null) live.Muted = value; Notify(); Notify(nameof(MuteText)); Notify(nameof(State)); ScheduleSave(); } }
    public bool AutoStart
    {
        get => autoStart;
        set
        {
            if (value == autoStart) return;
            try
            {
                login.Set(value);
                autoStart = login.Enabled;
                Status = autoStart ? "Sonora будет запускаться в трее при входе в Windows" : "Автозапуск отключён";
            }
            catch (Exception ex) { Status = "Автозапуск · " + ex.Message; }
            Notify();
        }
    }
    public bool IsolateBridge
    {
        get => preferences.IsolateBridge;
        set
        {
            if (value == IsolateBridge || !CanChangeIsolation) return;
            preferences = preferences with { IsolateBridge = value };
            Notify(); Notify(nameof(SharingHint)); ScheduleSave();
        }
    }
    public bool CanChangeIsolation => !Live && Idle;
    public string SharingHint => Monitor
        ? "При показе всего экрана звук из наушников может попасть в трансляцию. Выключите «Мониторинг себя» в студии."
        : !IsolateBridge ? "Общий микшер Windows может передать голос в звук демонстрации Discord."
        : "Виртуальный кабель работает в режиме Exclusive. Если он занят, эфир не запустится. Меняйте режим до начала эфира.";
    public bool Monitor
    {
        get => monitor;
        set
        {
            if (monitor == value || busy) return;
            bool restart = Live;
            Stop(); monitor = value; Notify(); Notify(nameof(State)); Notify(nameof(SharingHint)); ScheduleSave();
            if (restart) _ = Run("live");
        }
    }
    public string DeviceTag => $"{Input?.Model switch
    {
        Microphone.FifineAM8 => "Fifine AM8",
        Microphone.QuadCast => "HyperX QuadCast",
        Microphone.QuadCast2 => "HyperX QuadCast 2",
        _ => Input?.Name ?? "Нет микрофона"
    }}  ·  {(Input?.Rate ?? P.Rate) / 1000.0:0.#} kHz";
    public string RateTag => $"{P.Rate / 1000.0:0.#} kHz   /   24 bit";
    public bool HasMsi => VirtualDriverManager.Available;
    public bool ShowCable => !HasMsi;
    public bool CanInstall => HasMsi || CableInstaller.Available;
    public string DriverTitle => HasMsi ? "Virtual Mic Bridge" : "VB-CABLE  /  VB-Audio";
    public string InstallLabel => HasMsi ? "Установить Virtual Mic Bridge" :
        Devices.Bridges.Any(Devices.IsCableInput) ? "Управление VB-CABLE" : "Запустить установщик VB-CABLE";
    public string Installer => HasMsi ? "Установка Virtual Mic Bridge потребует прав администратора." :
        !CableInstaller.Available ? "Откройте сайт VB-Audio, скачайте VB-CABLE для Windows и запустите VBCABLE_Setup_x64.exe из распакованного архива." :
        Devices.Bridges.Any(Devices.IsCableInput) ? "В Sonora выберите CABLE Input, в Discord или OBS — CABLE Output. Удаление доступно в установщике VB-Audio." :
        "Установщик VB-Audio уже включён в сборку. Подтвердите запрос Windows, нажмите Install Driver и перезагрузите компьютер.";
    string driverMessage = "";
    public string DriverMessage
    {
        get => driverMessage;
        private set { driverMessage = value; Notify(); if (value.Length > 0) Status = value; }
    }
    public string ProfilePath => Path.Combine(root, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input?.Id ?? "offline"))) + ".json");
    public Endpoint? Input
    {
        get => input;
        set
        {
            if (value == null || value.Id == input?.Id || busy) return;
            try { Select(value); } catch (Exception e) { Status = e.Message; Notify(); }
        }
    }
    public Endpoint? Output { get => output; set { if (value == null || value == output) return; Stop(); output = value; Notify(); ScheduleSave(); } }
    public Endpoint? Bridge { get => bridge; set { if (value == null || value == bridge) return; Stop(); bridge = value; Notify(); Notify(nameof(State)); ScheduleSave(); } }
    public int[] Rates => [48000, 44100];
    public int[] HumOptions => [50, 60];
    public Source[] Sources => Enum.GetValues<Source>();
    public Target[] Targets => Enum.GetValues<Target>();
    public Lighting[] Modes => Enum.GetValues<Lighting>();
    public int Rate
    {
        get => P.Rate;
        set
        {
            if (value == P.Rate || value is not (44100 or 48000)) return;
            try
            {
                Stop(); Rack.Save(P); Rack.Dispose(); P.Rate = value; Rebuild();
                if (P.Plugins.Count > 0) Status = "Частота изменена. Повторно подключите VST.";
            }
            catch (Exception e) { Status = e.Message; Notify(); }
        }
    }
    public bool Exclusive { get => P.Exclusive; set { if (value == P.Exclusive) return; Stop(); P.Exclusive = value; Notify(); ScheduleSave(); } }
    public Lighting Lights { get => P.Lights; set { P.Lights = value; Notify(); ScheduleSave(); } }
    public int Hum { get => P.Hum; set { if (value is 50 or 60) { P.Hum = value; Update(); Notify(); } } }
    public Source Source { get => P.Model.Source; set { P.Model.Source = value; Notify(); Update(); } }
    public Target Target { get => P.Model.Target; set { if (value == Target) return; P.Model.Target = value; P.Model.Custom = []; Notify(); ResetBands(); Update(); } }
    public bool Flat { get => P.Model.Flat; set { P.Model.Flat = value; Update(); Notify(); } }
    public bool Presence { get => P.Model.Presence; set { P.Model.Presence = value; Update(); Notify(); } }
    public bool Rolloff { get => P.Model.Rolloff; set { P.Model.Rolloff = value; Update(); Notify(); } }
    public bool LowCut { get => P.Model.LowCut; set { P.Model.LowCut = value; Update(); Notify(); } }
    public string[] Files { get; private set; } = [];
    public string? SelectedFile { get => selectedFile; set { selectedFile = value; Notify(); } }
    public PluginItem[] Plugins { get; private set; } = [];
    public Module[] Modules { get; private set; } = [];
    public Group[] Dynamics { get; private set; } = [];
    public Dial[] Preamp { get; private set; } = [];
    public Dial[] Modeling { get; private set; } = [];
    public BandControl[] Eq { get; private set; } = [];
    public BandControl[] Custom { get; private set; } = [];
    public float InputPeak => live?.InputPeak ?? 0;
    public float OutputPeak => live?.OutputPeak ?? 0;
    public event Action? Changed;

    public MainViewModel(IDialogs dialogs, string? home = null)
    {
        this.dialogs = dialogs;
        root = home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sonora", "Profiles");
        login = home == null ? new LoginStartup() : new LoginStartup(Path.Combine(root, "Startup"));
        try { autoStart = login.Enabled; }
        catch (Exception ex) { Status = "Автозапуск · " + ex.Message; }
        Action = new(async command => await Run(command));
        Rebuild();
    }

    internal void ScheduleSave()
    {
        ForgetReset();
        if (ready && !disposed) saveDue = Environment.TickCount64 + 750;
    }

    void NotifyReset()
    {
        Notify(nameof(ResetLabel)); Notify(nameof(ResetIcon)); Notify(nameof(ResetHint));
    }

    void ForgetReset()
    {
        if (undo == null) return;
        var old = undo;
        undo = null;
        NotifyReset();
        old.Effects?.Dispose();
    }

    async Task ResetSection()
    {
        if (!ready) return;
        var section = (Section)Page;
        string title = Menu[Page].Title;
        var previous = undo;
        var next = previous?.Profile ?? (section == Section.Presets ?
            RestoreVoice() : SectionDefaults.Reset(P, section, input?.Model));
        bool nextMonitor = section == Section.Studio ? previous?.Monitor ?? false : monitor;
        bool rateChanged = next.Rate != P.Rate;
        bool restart = Live && (rateChanged || next.Exclusive != P.Exclusive || monitor != nextMonitor);
        if (rateChanged && previous == null) Rack.Save(P);
        if (restart) Stop();

        ResetPoint? checkpoint = null;
        if (previous == null)
        {
            var camera = section == Section.Studio ? ResetCamera?.Invoke() : null;
            var effects = section == Section.Plugins || rateChanged ? Rack.Suspend() : null;
            checkpoint = new(P, monitor, Files, SelectedFile, effects, camera);
        }
        else
        {
            previous.Effects?.Restore(next);
            previous.RestoreCamera?.Invoke();
            ForgetReset();
        }
        if (section == Section.Plugins)
        {
            Files = previous?.Files ?? [];
            SelectedFile = previous?.Selection;
        }
        monitor = nextMonitor;
        P = next;
        Rebuild(section == Section.Presets);
        undo = checkpoint;
        NotifyReset();
        if (restart) await Start();
        if (section == Section.Presets)
            Status = previous == null ? "Возвращён звук до применения пресетов" : "Пресет восстановлен";
        else if (previous == null && rateChanged && P.Plugins.Count > 0)
            Status = "Частота сброшена. Подключите VST заново или отмените сброс.";
        else
            Status = previous == null ? $"{title} · исходные настройки восстановлены" : $"{title} · сброс отменён";
        SaveNow(false);
    }

    void Update(bool transition)
    {
        live?.Update(P, transition);
        if (OnPresets) PreviewVoice();
        Changed?.Invoke();
        ScheduleSave();
    }
    void Update() => Update(false);
    void ResetBands()
    {
        Custom = P.Model.Custom.Select((_, i) => new BandControl(P.Model.Custom, i, Update)).ToArray();
        Notify(nameof(Custom));
    }
    void RefreshPlugins()
    {
        Plugins = P.Plugins.Select((_, i) => new PluginItem(this, i, Rack.At(i) != null)).ToArray();
        Notify(nameof(Plugins));
    }
    void Rebuild(bool transition = false)
    {
        Dial D(string label, double min, double max, string unit, Func<double> read, Action<double> write) =>
            new(label, min, max, unit, read, x => { write(x); Update(); });
        Modules = P.Order.Select(stage => new Module(P, stage, Update)).ToArray();
        Eq = P.Eq.Select((_, i) => new BandControl(P.Eq, i, Update)).ToArray();
        Preamp = [D("Gain",-36,36,"dB",()=>P.Gain,x=>P.Gain=x),D("Boost",0,200,"%",()=>P.Boost,x=>P.Boost=x),
            D("Лимитер",-12,0,"dB",()=>P.Ceiling,x=>P.Ceiling=x)];
        Modeling = [D("Дистанция",5,30,"см",()=>P.Model.Distance,x=>P.Model.Distance=x),
            D("Mix",0,100,"%",()=>P.Model.Mix,x=>P.Model.Mix=x)];
        Dynamics = [
            new("Очистка сигнала",[
                D("Spectral NR",0,100,"%",()=>P.Reduction,x=>P.Reduction=x),
                D("Сибилянты",-60,0,"dB",()=>P.Sibilance,x=>P.Sibilance=x),
                D("De-Esser",0,24,"dB",()=>P.DeEss,x=>P.DeEss=x)]),
            new("Noise Gate",[
                D("Порог",-90,0,"dB",()=>P.Gate,x=>P.Gate=x),
                D("Attack",0.1,100,"мс",()=>P.GateAttack,x=>P.GateAttack=x),
                D("Hold",0,1000,"мс",()=>P.Hold,x=>P.Hold=x),
                D("Release",1,2000,"мс",()=>P.GateRelease,x=>P.GateRelease=x)]),
            new("Компрессор",[
                D("Порог",-60,0,"dB",()=>P.Threshold,x=>P.Threshold=x),
                D("Ratio",1,30,"×",()=>P.Ratio,x=>P.Ratio=x),
                D("Attack",0.1,200,"мс",()=>P.Attack,x=>P.Attack=x),
                D("Release",1,2000,"мс",()=>P.Release,x=>P.Release=x),
                D("Knee",0,24,"dB",()=>P.Knee,x=>P.Knee=x),
                D("Make-up",-12,24,"dB",()=>P.Makeup,x=>P.Makeup=x)])];
        ResetBands(); RefreshPlugins(); Notify(null); Update(transition);
    }

    void Store(bool capturePlugins = true)
    {
        if (!ready) return;
        saveDue = 0;
        preferences = preferences with
        {
            Input = input?.Id ?? preferences.Input, Output = output?.Id ?? preferences.Output,
            Bridge = bridge?.Id ?? preferences.Bridge, Monitor = monitor, Muted = muted
        };
        preferences.Write(SettingsPath);
        if (capturePlugins) Rack.Save(P);
        Presets.Write(ProfilePath, P);
    }

    internal bool UpdateReady => ready && !disposed && Idle && !Live && saveDue == 0;
    internal void SaveForUpdate()
    {
        if (!UpdateReady) throw new InvalidOperationException();
        Store();
    }

    internal void SaveNow(bool capturePlugins = true)
    {
        try { Store(capturePlugins); }
        catch (Exception ex) { Status = "Не удалось сохранить настройки · " + ex.Message; }
    }
    void Select(Endpoint? next)
    {
        Stop(); Store();
        var previous = input;
        input = next;
        try
        {
            P = File.Exists(ProfilePath) ? Presets.Read(ProfilePath) : SectionDefaults.ForInput(next?.Model);
        }
        catch { input = previous; throw; }
        ready = true;
        Rack.Dispose(); Rebuild();
        if (OnPresets) PreviewVoice(true);
        Status = P.Plugins.Count == 0 ? "Профиль устройства загружен" : "Профиль загружен. Подключите доверенные VST вручную.";
    }
    async Task Refresh(bool initial, bool followDefault = false)
    {
        var devices = await Task.Run(() => Devices.Scan());
        if (disposed) return;
        if (initial)
        {
            preferences = LocalSettings.Read(SettingsPath);
            muted = preferences.Muted;
        }
        var next = followDefault ? devices.Inputs.FirstOrDefault() :
            devices.Inputs.FirstOrDefault(x => x.Id == (input?.Id ?? preferences.Input)) ?? devices.Inputs.FirstOrDefault();
        var newOutput = devices.Outputs.FirstOrDefault(x => x.Id == (output?.Id ?? preferences.Output)) ?? devices.Outputs.FirstOrDefault();
        var newBridge = devices.Bridges.FirstOrDefault(x => x.Id == (bridge?.Id ?? preferences.Bridge)) ?? devices.Bridges.FirstOrDefault();
        // Avoid redirecting monitoring to speakers if the saved headphones have disappeared.
        if (initial) monitor = preferences.Monitor && newOutput != null && newOutput.Id == preferences.Output;
        if (newBridge?.Id != bridge?.Id || monitor && newOutput?.Id != output?.Id) Stop();
        if (!initial && (newOutput?.Id != output?.Id || newBridge?.Id != bridge?.Id)) ForgetReset();
        if (!initial && newOutput?.Id != output?.Id) monitor = false;
        output = newOutput;
        bridge = newBridge;
        Devices = devices;
        if (!ready || next?.Id != input?.Id) Select(next); else input = next;
        if (bridge != null) Overlay = false;
        else if (initial) Overlay = !preferences.Dismissed;
        if (input == null) Status = "Нет доступного входа. Подключите микрофон и обновите список.";
        else if (!Live && P.Plugins.Count == 0) Status = bridge == null ? "Без моста доступны анализ и мониторинг" :
            Devices.IsCableInput(bridge) ? "CABLE Input подключён · выберите CABLE Output в Discord / OBS" :
            "В Discord / OBS выберите парный вход виртуального кабеля";
        Notify(null);
    }
    public async Task Initialize() => await Run("init");
    public void Move(Module source, Module target)
    {
        var order = P.Order.ToList();
        int a = order.IndexOf(source.Stage), b = order.IndexOf(target.Stage);
        if (a < 0 || b < 0 || a == b) return;
        order.RemoveAt(a); order.Insert(b, source.Stage);
        P.Order = order.ToArray();
        Modules = P.Order.Select(stage => new Module(P, stage, Update)).ToArray(); Notify(nameof(Modules)); Update();
    }
    async Task Start()
    {
        if (input == null) throw new InvalidOperationException("Сначала выберите микрофон");
        if (Monitor && Output == null) throw new InvalidOperationException("Выберите наушники для мониторинга");
        var engine = new LiveEngine(new(input.Id, Bridge?.Id, Monitor ? Output?.Id : null, P.Rate, P.Exclusive,
            IsolateBridge), P, Rack, Muted);
        live = engine;
        try
        {
            await engine.Ready;
            Status = engine.Format + (Bridge != null ? "  →  В Discord / OBS выберите парный вход кабеля" : "");
        }
        catch { Stop(); throw; }
        Notify(null);
    }
    void Stop()
    {
        if (live == null) return;
        live.Dispose(); live = null;
        Status = "Эфир остановлен"; Notify(null);
    }
    public void Tick(bool analyze = true)
    {
        if (live?.Failure is Exception ex) { Stop(); Status = ex.Message; }
        if (saveDue != 0 && !busy && Environment.TickCount64 >= saveDue) SaveNow(false);
        if (analyze) Analyzer.Snapshot();
    }

    void Test()
    {
        if (Live)
        {
            Status = $"Вход {20 * Math.Log10(InputPeak + 1e-6):F1} dBFS   /   Выход {20 * Math.Log10(OutputPeak + 1e-6):F1} dBFS";
            return;
        }
        var processor = new Processor(P, Rack);
        float[] signal = new float[480];
        for (int i = 0; i < 30; i++)
        {
            for (int j = 0; j < signal.Length; j++)
            {
                double phase = Math.Tau * (i * signal.Length + j) * 220 / P.Rate;
                signal[j] = (float)(0.24 * Math.Sin(phase) + 0.085 * Math.Sin(phase * 3) + 0.04 * Math.Sin(phase * 7));
            }
            processor.Process(signal); test.Push(signal);
        }
        test.Snapshot();
        Status = $"Тест DSP · 220 Hz · выход {20 * Math.Log10(processor.Peak + 1e-6):F1} dBFS · без воспроизведения";
    }

    public async Task Run(object? command)
    {
        if (busy || disposed) return;
        busy = true; Notify(nameof(Idle)); Notify(nameof(CanReset)); Notify(nameof(CanApplyVoice)); Notify(nameof(CanChangeIsolation));
        try
        {
            switch (command)
            {
                case "init": case "default": await Refresh(command is "init", command is "default"); break;
                case "refresh":
                    DriverMessage = "Ищу виртуальные аудиоустройства…";
                    await Refresh(false);
                    DriverMessage = bridge == null ? "Виртуальный выход пока не найден." : "";
                    break;
                case "close":
                    Overlay = false; DriverMessage = "";
                    preferences = preferences with { Dismissed = true };
                    ScheduleSave(); break;
                case "live": if (Live) Stop(); else await Start(); break;
                case "mute": Muted = !Muted; break;
                case "test": Test(); break;
                case "save":
                    if (input == null) throw new InvalidOperationException("Выберите микрофон или экспортируйте JSON");
                    Store(); Status = "Профиль сохранён для текущего микрофона"; break;
                case "export": if (dialogs.Preset(true) is string file) { Rack.Save(P); Presets.Write(file, P); Status = "JSON сохранён"; } break;
                case "import":
                    if (dialogs.Preset(false) is string path)
                    {
                        var parsed = Presets.Read(path);
                        Stop(); Rack.Dispose(); P = parsed; Rebuild();
                        Status = P.Plugins.Count == 0 ? "Профиль импортирован" : "Данные VST импортированы. Подключите только доверенные плагины и пресеты.";
                    }
                    break;
                case "applyVoice": ApplyVoice(); break;
                case "resetSection": await ResetSection(); break;
                case "reset":
                    if (dialogs.Confirm("Сбросить весь профиль этого микрофона, включая порядок модулей и цепочку VST? Эфир остановится."))
                    {
                        Stop(); Rack.Dispose(); P = SectionDefaults.ForInput(input?.Model);
                        Rebuild(); Store(false); Status = "Профиль микрофона сброшен";
                    }
                    break;
                case "custom":
                    if (Custom.Length == 0)
                    {
                        var filters = Curves.Studio(P.Model);
                        P.Model.Custom = filters.Length > 0 ? filters : P.Eq.ToArray();
                    }
                    else P.Model.Custom = [];
                    ResetBands(); Update(); break;
                case "scan":
                    if (dialogs.Folder() is string dir)
                    {
                        Files = await Task.Run(() => EffectRack.Scan(dir));
                        ForgetReset();
                        Notify(nameof(Files)); SelectedFile = Files.FirstOrDefault();
                        Status = $"Кандидатов VST · {Files.Length}. Загружайте только доверенные файлы.";
                    }
                    break;
                case "add":
                    if (SelectedFile == null) throw new InvalidOperationException("Выберите файл плагина");
                    Rack.Add(P, SelectedFile); ForgetReset(); RefreshPlugins(); SaveNow(); Status = "Плагин добавлен"; break;
                case PluginItem item:
                    if (Rack.At(item.Index) is Effect fx) dialogs.Editor(item.Name, fx);
                    else if (dialogs.Plugin(item.Name) is string dll)
                    {
                        if (!dialogs.Confirm("Загрузить нативный плагин и передать ему данные пресета? Используйте только доверенные файлы.")) break;
                        Rack.Add(P, dll, item.Index); RefreshPlugins();
                    }
                    ForgetReset(); SaveNow();
                    break;
                case (PluginItem item, int step):
                    int i = item.Index;
                    if (step == 0) Rack.Remove(P, i);
                    else if (i + step >= 0 && i + step < Plugins.Length) Rack.Move(P, i, i + step);
                    RefreshPlugins(); ScheduleSave(); break;
                case "Install" when !HasMsi:
                    if (!CableInstaller.Available)
                    {
                        Notify(nameof(CanInstall)); Notify(nameof(Installer));
                        DriverMessage = "Нет локального пакета. Используйте сайт VB-Audio.";
                        break;
                    }
                    if (Live && !dialogs.Confirm("Остановить эфир и открыть установщик VB-CABLE?")) break;
                    Stop();
                    var message = await CableInstaller.RunAsync(new Progress<string>(s => DriverMessage = s));
                    if (disposed) break;
                    await Refresh(false);
                    DriverMessage = message;
                    break;
                case "Install":
                case "Repair":
                case "Remove":
                    if (!HasMsi) break;
                    var operation = Enum.Parse<DriverAction>((string)command);
                    if (operation != DriverAction.Install && !dialogs.Confirm("Изменить установку Virtual Mic Bridge?")) break;
                    Stop(); string result = await VirtualDriverManager.Run(operation); await Refresh(false); DriverMessage = result; break;
            }
        }
        catch (Exception ex)
        {
            if (command is "Install" or "Remove" or "Repair" or "refresh") DriverMessage = ex.Message;
            else Status = ex.Message;
        }
        finally { busy = false; Notify(nameof(Idle)); Notify(nameof(CanReset)); Notify(nameof(CanApplyVoice)); Notify(nameof(CanChangeIsolation)); }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
        try { Store(); }
        finally { try { ForgetReset(); } finally { Rack.Dispose(); } }
    }
}
