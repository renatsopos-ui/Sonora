using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Graphics;
using Core.Hardware;
using Core.VST;
using Microsoft.Win32;
using UI.WPF.ViewModels;
using UI.WPF.Updates;

namespace UI.WPF;

public partial class MainWindow : Window, IDialogs
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    readonly MainViewModel vm;
    readonly UpdateController updates;
    readonly bool initialize;
    StudioScene? scene;
    DeviceWatcher? watcher;
    TrayMenu? tray;
    DeckBridge? deck;
    bool quitting, ending;
    Microphone? current;
    Point? dragStart;
    Module? dragging;
    bool compact, loaded;
    public MainWindow() : this(true, null) { }
    public MainWindow(bool initialize, string? home)
    {
        this.initialize = initialize;
        InitializeComponent();
        vm = new(this, home) { ResetCamera = () => scene?.ResetCamera() };
        DataContext = vm;
        updates = new(() => loaded && !ending && !quitting && vm.UpdateReady && IsEnabled &&
            OwnedWindows.Count == 0 && Mouse.LeftButton == MouseButtonState.Released && !IsKeyboardFocusWithinEditor(), InstallUpdate);
        UpdatesPanel.DataContext = updates;
        vm.Changed += Redraw;
        vm.PropertyChanged += OnChange;
        timer.Tick += Render;
        Loaded += Start;
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(1);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        if (Width < 1100) SetRail(true);
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try { tray = new TrayMenu(vm, Restore, Quit, () => IsEnabled && OwnedWindows.Count == 0); }
        catch (Exception ex) { vm.Status = "Трей недоступен · " + ex.Message; }
    }

    internal void StartInTray()
    {
        new WindowInteropHelper(this).EnsureHandle();
        if (tray == null) { Show(); return; }
        timer.Interval = TimeSpan.FromMilliseconds(500);
        Start(this, new RoutedEventArgs());
    }

    internal void Restore()
    {
        if (quitting || ending) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (loaded) SetScene(vm.Input?.Model ?? Microphone.Studio);
        timer.Interval = TimeSpan.FromMilliseconds(40);
        Activate();
    }

    internal void EndSession()
    {
        ending = true;
        vm.SaveNow();
    }

    internal void Quit()
    {
        quitting = true;
        Close();
    }

    void QuitClick(object sender, RoutedEventArgs e) => Quit();

    static bool IsKeyboardFocusWithinEditor() => Keyboard.FocusedElement is TextBox or ComboBox { IsDropDownOpen: true };

    async void CheckUpdates(object sender, RoutedEventArgs e) => await updates.Check();

    void InstallUpdate(UpdateFile file)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "coreclr.dll")) ||
            !string.Equals(Path.GetFileName(Environment.ProcessPath), "Sonora.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Обновление доступно в сборке Windows x64");
        vm.SaveForUpdate();
        var setup = UpdateController.Setup(file.Path, AppContext.BaseDirectory, !IsVisible || WindowState == WindowState.Minimized);
        using var process = System.Diagnostics.Process.Start(setup) ?? throw new InvalidOperationException();
        Quit();
    }

    async Task<byte> DeckCommand(bool toggle)
    {
        if (quitting || ending || !loaded) return 3;
        bool before = vm.Live;
        if (toggle && vm.Idle && OwnedWindows.Count == 0) await vm.Run("live");
        int state = !vm.Live ? 0 : vm.Muted ? 2 : 1;
        return (byte)(state | (toggle && before == vm.Live ? 128 : 0));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!quitting && !ending && tray != null)
        {
            e.Cancel = true;
            vm.SaveNow();
            Hide();
            timer.Interval = TimeSpan.FromMilliseconds(500);
        }
        base.OnClosing(e);
    }

    async void Start(object sender, RoutedEventArgs e)
    {
        if (loaded) return;
        loaded = true;
        if (initialize)
        {
            await vm.Initialize();
            if (!loaded) return;
            deck = new DeckBridge(toggle => Dispatcher.InvokeAsync(() => DeckCommand(toggle)).Task.Unwrap());
            try { watcher = new DeviceWatcher(); }
            catch (Exception e1) { vm.Status = "Отслеживание устройств недоступно · " + e1.Message; }
            _ = updates.Check();
            _ = updates.ClearInstalledDownload();
        }
        if (!loaded) return;
        if (IsVisible) SetScene(vm.Input?.Model ?? Microphone.Studio);
        timer.Start();
    }
    void OnChange(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(vm.State)) tray?.Refresh();
        if (loaded && IsVisible && (e.PropertyName is null or nameof(vm.Input)))
            SetScene(vm.Input?.Model ?? Microphone.Studio);
    }
    void SetScene(Microphone model)
    {
        if (current == model) return;
        current = model;
        try
        {
            if (scene == null) { scene = new StudioScene(model); Scene.Content = scene.View; }
            else scene.Select(model);
        }
        catch (Exception ex)
        {
            Scene.Content = null;
            scene?.Dispose(); scene = null;
            Scene.Content = new TextBlock { Text = "3D · " + ex.Message, TextWrapping = TextWrapping.Wrap, Margin = new(22, 70, 22, 32) };
        }
    }
    void Redraw() { Equalizer.InvalidateVisual(); ModelChart.InvalidateVisual(); }
    static void Level(float peak, ProgressBar meter, TextBlock label)
    {
        double db = 20 * Math.Log10(peak + 1e-10);
        meter.Value = Math.Clamp((db + 60) / 60, 0, 1) * 100;
        label.Text = db < -80 ? "−∞ dBFS" : $"{db:F1} dBFS";
        label.Foreground = (Brush)label.FindResource(db > -1 ? "Mint" : "Ink");
    }
    void Render(object? sender, EventArgs e)
    {
        if (!loaded) return;
        if (vm.Idle && watcher != null && watcher.TryRead(out bool follow))
            _ = vm.Run(follow ? "default" : "refresh");
        bool visible = IsVisible && WindowState != WindowState.Minimized;
        vm.Tick(visible);
        if (!visible) return;
        if (vm.Page == 0)
        {
            Level(vm.InputPeak, InBar, InText); Level(vm.OutputPeak, OutBar, OutText);
            Wave.InvalidateVisual();
            scene?.Update(vm.P.Lights, vm.Muted, vm.OutputPeak, vm.Analyzer.Spectrum);
        }
        else if (vm.Page == 1) Equalizer.InvalidateVisual();
    }

    void BeginDrag(object sender, MouseButtonEventArgs e) => dragStart = e.GetPosition(this);
    void DragModule(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || dragStart == null) return;
        if ((e.GetPosition(this) - dragStart.Value).Length < 7) return;
        dragStart = null;
        dragging = (Module)((Border)sender).DataContext;
        try { DragDrop.DoDragDrop((Border)sender, dragging.Name, DragDropEffects.Move); }
        finally { dragging = null; }
    }
    void DropModule(object sender, DragEventArgs e)
    {
        if (dragging != null && ((Border)sender).DataContext is Module target)
            vm.Move(dragging, target);
    }
    async void PluginMove(object sender, RoutedEventArgs e)
    {
        var b = (Button)sender;
        await vm.Run(((PluginItem)b.DataContext, int.Parse((string)b.Tag)));
    }
    void Exit(object sender, RoutedEventArgs e) => Close();
    void CableWebsite(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://vb-audio.com/Cable/")
            { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            vm.Status = "Откройте https://vb-audio.com/Cable/ в браузере.";
        }
    }
    void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void SetRail(bool value)
    {
        compact = value; Rail.Width = new(value ? 74 : 208);
        SideInfo.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }
    void Compact(object sender, RoutedEventArgs e)
    {
        SetRail(!compact);
        WindowState = WindowState.Normal;
        Width = Math.Min(compact ? 970 : 1280, SystemParameters.WorkArea.Width);
        Height = Math.Min(compact ? 680 : 845, SystemParameters.WorkArea.Height);
    }
    protected override void OnClosed(EventArgs e)
    {
        loaded = false;
        updates.Dispose();
        deck?.Dispose();
        timer.Stop(); timer.Tick -= Render; vm.PropertyChanged -= OnChange;
        Scene.Content = null;
        try { vm.Dispose(); }
        catch (Exception ex)
        {
            if (!ending) MessageBox.Show(ex.Message, "Sonora · сохранение профиля", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { tray?.Dispose(); watcher?.Dispose(); scene?.Dispose(); base.OnClosed(e); }
    }

    string? IDialogs.Preset(bool write)
    {
        FileDialog dialog = write ? new SaveFileDialog { FileName = "Sonora.json" } : new OpenFileDialog();
        dialog.Filter = "Sonora |*.json"; dialog.DefaultExt = ".json";
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }
    string? IDialogs.Folder()
    {
        var picker = new OpenFolderDialog { Title = "Папка VST2 / VST3" };
        return picker.ShowDialog(this) == true ? picker.FolderName : null;
    }
    string? IDialogs.Plugin(string name)
    {
        var dialog = new OpenFileDialog { FileName = name, Filter = "VST |*.dll;*.vst3" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }
    bool IDialogs.Confirm(string message) => MessageBox.Show(this, message, "Sonora", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    void IDialogs.Editor(string name, Effect effect)
    {
        var window = new Window
        {
            Owner = this,
            Title = name,
            Width = 640,
            Height = 480,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background
        };
        var idle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        idle.Tick += (_, _) => effect.Idle();
        Exception? error = null;
        window.ContentRendered += Attach;
        void Attach(object? sender, EventArgs e)
        {
            window.ContentRendered -= Attach;
            try
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                void Resize(int width, int height)
                {
                    if (!window.Dispatcher.CheckAccess()) { window.Dispatcher.BeginInvoke(() => Resize(width, height)); return; }
                    if (!window.IsVisible) return;
                    window.Width = Math.Clamp(width / dpi.DpiScaleX + 2 * SystemParameters.ResizeFrameVerticalBorderWidth, 100, 8192);
                    window.Height = Math.Clamp(height / dpi.DpiScaleY + SystemParameters.CaptionHeight + 2 * SystemParameters.ResizeFrameHorizontalBorderHeight, 80, 8192);
                }
                var size = effect.Open(new WindowInteropHelper(window).Handle, (float)dpi.DpiScaleX, Resize);
                Resize(size.Width, size.Height); idle.Start();
            }
            catch (Exception ex) { error = ex; window.Close(); }
        }
        window.Closing += (_, _) => { idle.Stop(); effect.Close(); };
        window.ShowDialog();
        if (error != null) throw error;
    }
}
