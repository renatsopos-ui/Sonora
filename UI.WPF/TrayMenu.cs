using System.Drawing;
using Forms = System.Windows.Forms;
using UI.WPF.ViewModels;

namespace UI.WPF;

internal sealed class TrayMenu : IDisposable
{
    readonly Icon icon;
    readonly Forms.ContextMenuStrip menu = new();
    readonly Forms.NotifyIcon notify;
    readonly MainViewModel vm;

    public TrayMenu(MainViewModel model, Action restore, Action exit, Func<bool> canAct)
    {
        vm = model;
        using var resource = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Sonora;component/Assets/Sonora.ico")).Stream;
        icon = new Icon(resource, 32, 32);
        var show = menu.Items.Add("Открыть Sonora", null, (_, _) => restore());
        menu.Items.Add(new Forms.ToolStripSeparator());
        var live = menu.Items.Add("Начать эфир", null, async (_, _) => await vm.Run("live"));
        var mute = menu.Items.Add("Выключить звук", null, async (_, _) => await vm.Run("mute"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        var quit = menu.Items.Add("Выход", null, (_, _) => exit());
        menu.Opening += (_, _) =>
        {
            bool available = canAct();
            show.Enabled = true;
            live.Enabled = available && vm.Idle && vm.Input != null;
            mute.Enabled = available && vm.Idle;
            live.Text = vm.Live ? "Остановить эфир" : "Начать эфир";
            mute.Text = vm.Muted ? "Включить звук" : "Выключить звук";
            quit.Enabled = available;
        };
        notify = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Text = "Sonora", Visible = true };
        notify.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) restore(); };
        Refresh();
    }

    public void Refresh() => notify.Text = "Sonora · " + vm.State;

    public void Dispose()
    {
        notify.Visible = false;
        notify.Dispose();
        menu.Dispose();
        icon.Dispose();
    }
}
