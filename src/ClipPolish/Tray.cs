using System.Windows;
using Forms = System.Windows.Forms;

namespace ClipPolish;

/// <summary>タスクトレイのアイコンとメニュー。</summary>
internal sealed class Tray : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _pause;

    public Tray(Shell shell)
    {
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/clip-polish.ico")).Stream;
        _pause = new Forms.ToolStripMenuItem("記録を止める", null, (_, _) => shell.TogglePause()) { CheckOnClick = false };
        var open = new Forms.ToolStripMenuItem("開く", null, (_, _) => shell.OpenPanel());
        var capture = new Forms.ToolStripMenuItem("画面を撮る", null, (_, _) => shell.Capture());
        var delayed = new Forms.ToolStripMenuItem("少し待ってから撮る", null, (_, _) => shell.CaptureLater());
        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange(
        [
            open, capture, delayed,
            new Forms.ToolStripSeparator(),
            _pause,
            new Forms.ToolStripMenuItem("ピン以外をすべて消す", null, (_, _) => shell.ClearFromTray()),
            new Forms.ToolStripMenuItem("設定", null, (_, _) => shell.OpenSettings()),
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("終了", null, (_, _) => shell.Quit()),
        ]);
        menu.Opening += (_, _) =>
        {
            open.ShortcutKeyDisplayString = shell.Settings.OpenKey;
            capture.ShortcutKeyDisplayString = shell.Settings.CaptureKey;
            delayed.ShortcutKeyDisplayString = shell.Settings.DelayedCaptureKey;
        };
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "clip polish",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                shell.OpenPanel();
            }
        };
    }

    public void ShowPaused(bool paused)
    {
        _pause.Checked = paused;
        _icon.Text = paused ? "clip polish (記録を止めています)" : "clip polish";
    }

    public void Say(string message) => _icon.ShowBalloonTip(4000, "clip polish", message, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
