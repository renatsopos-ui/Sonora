using System.Windows;

namespace UI.WPF;

public partial class App : Application
{
    EventWaitHandle? reopen;
    Mutex? running;
    RegisteredWaitHandle? listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (MainWindow != null) return;
        bool hidden = e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Sonora.LiveDSP.Open.27F2C018", out bool first);
        if (!first)
        {
            if (!hidden) reopen.Set();
            Shutdown();
            return;
        }
        running = new Mutex(false, @"Local\Sonora.LiveDSP.Running.27F2C018");
        var window = new MainWindow();
        MainWindow = window;
        listener = ThreadPool.RegisterWaitForSingleObject(reopen,
            (_, _) => Dispatcher.BeginInvoke(window.Restore), null, Timeout.Infinite, false);
        if (hidden) window.StartInTray();
        else window.Show();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel && MainWindow is UI.WPF.MainWindow window) window.EndSession();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        reopen?.Dispose();
        running?.Dispose();
        base.OnExit(e);
    }
}
