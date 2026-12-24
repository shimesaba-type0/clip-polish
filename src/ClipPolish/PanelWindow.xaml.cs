using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClipPolish.Core;
using ClipPolish.Win32;

namespace ClipPolish;

/// <summary>
/// clip polish の1枚のパネル。選ぶ・磨く・設定の画面を入れ替えて使う。
/// 選んだものの行き先は <see cref="IPasteTarget"/> として受け取り、どこへ貼るかは知らない。
/// </summary>
public partial class PanelWindow : Window
{
    private enum Mode
    {
        Pick,
        Crop,
        Words,
        Options,
    }

    /// <summary>これより長い文字は、入力欄に入れると固まってしまう。</summary>
    private const int MaxEditLength = 1_000_000;

    private readonly IntPtr _handle;
    private readonly bool _glassWorks;
    private readonly DispatcherTimer _toastTimer = new();
    private readonly Dictionary<Mode, (int X, int Y)> _moved = [];
    private Mode _mode = Mode.Pick;
    private IPasteTarget? _target;
    private (int X, int Y) _mouse;
    private RectI? _caret;
    private Action? _undo;

    /// <summary>通知が出ている間に続けて消した数。まとめて元に戻せるようにする。</summary>
    private int _deleted;

    /// <summary>貼っている途中。キーを受け付けない。</summary>
    private bool _pasting;

    internal PanelWindow(Shell shell)
    {
        Shell = shell;
        InitializeComponent();
        Pick.Attach(this);
        Crop.Attach(this);
        Words.Attach(this);
        Options.Attach(this);
        _handle = new WindowInteropHelper(this).EnsureHandle();

        // うしろを透かすため、WPF が塗る下地を透明にする
        HwndSource.FromHwnd(_handle)!.CompositionTarget!.BackgroundColor = Colors.Transparent;

        // 標準の閉じるボタンがガラスの上に透けて出るので、外す (WS_SYSMENU)
        Native.SetWindowLongPtr(_handle, -16, Native.GetWindowLongPtr(_handle, -16) & ~0x80000);

        // Alt+Tab の一覧に出さない (WS_EX_TOOLWINDOW)
        Native.SetWindowLongPtr(_handle, -20, Native.GetWindowLongPtr(_handle, -20) | 0x80);
        _glassWorks = Backdrop.Apply(_handle);
        ApplyLook();
        shell.History.Changed += OnHistoryChanged;
        _toastTimer.Tick += (_, _) => HideToast();
        ToastUndo.Click += (_, _) =>
        {
            var undo = _undo;
            HideToast();
            undo?.Invoke();
        };
        Glass.MouseLeftButtonDown += OnGrab;
    }

    internal Shell Shell { get; }

    internal History History => Shell.History;

    internal Settings Settings => Shell.Settings;

    internal void Open(IPasteTarget target)
    {
        if (IsVisible && _mode != Mode.Pick)
        {
            // 磨いている途中なら、続きのまま貼り先だけ新しくする
            if (target.Exists)
            {
                _target = target;
            }

            BringUp();
            return;
        }

        _target = target;
        _caret = target.Caret;
        Native.GetCursorPos(out var p);
        _mouse = (p.X, p.Y);
        History.Expire(DateTimeOffset.Now, Settings.Keep);
        HideToast();
        Switch(Mode.Pick);
        Pick.Reset();
        BringUp();
    }

    /// <summary>パネルが前にあるときに、開くキーをもう一度押した。</summary>
    internal void OnHotkeyWhileOpen()
    {
        if (_mode == Mode.Pick)
        {
            Dismiss();
        }
    }

    /// <summary>何も貼らずに閉じて、元のアプリに戻る。</summary>
    internal void Dismiss()
    {
        _target?.TakeFocus();
        HidePanel();
    }

    internal void HideIfPicking()
    {
        if (IsVisible && _mode is Mode.Pick or Mode.Options)
        {
            HidePanel();
        }
    }

    internal void BackToPick()
    {
        Switch(Mode.Pick);
        Pick.Refresh();
        Pick.FocusSearch();
    }

    internal void ShowSettings()
    {
        Switch(Mode.Options);
        Options.Load(_glassWorks);
    }

    internal void Polish(ClipItem item)
    {
        switch (item.Kind)
        {
            case ClipKind.Image:
                Switch(Mode.Crop);
                Crop.Load(item);
                break;
            case ClipKind.File:
                Toast("ファイルはそのまま貼れます。磨けるのは画像と文字です");
                break;
            case var _ when item.Text.Length > MaxEditLength:
                Toast("長すぎて磨けません。そのままなら貼れます");
                break;
            default:
                Switch(Mode.Words);
                Words.Load(item);
                break;
        }
    }

    internal async void Paste(ClipItem item, bool plain)
    {
        var target = _target;
        if (target is null || _pasting)
        {
            return;
        }

        _pasting = true;
        PasteResult result;
        try
        {
            result = await target.PasteAsync(item, plain, HidePanel);
        }
        finally
        {
            _pasting = false;
        }

        switch (result)
        {
            case PasteResult.Elevated:
                Shell.Say("管理者権限のアプリには貼れません。クリップボードに入れたので、Ctrl+V で貼ってください。");
                break;
            case PasteResult.NoTarget:
                Shell.Say("クリップボードに入れました。貼りたい所で Ctrl+V を押してください。");
                break;
            case PasteResult.ClipboardBusy:
                Toast("ほかのアプリがクリップボードを使っていて、貼れませんでした。もう一度試してください");
                break;
        }
    }

    /// <param name="edited">磨いた後の画像。何も変えていなければ null。</param>
    internal void PasteImage(ClipItem item, BitmapSource? edited)
    {
        const string suffix = "(磨いた版)";
        if (edited is not null)
        {
            var title = item.Title.EndsWith(suffix, StringComparison.Ordinal) ? item.Title : item.Title + suffix;
            item = History.Add(Images.FromBitmap(edited, title, "clip polish", DateTimeOffset.Now));
        }

        Paste(item, plain: false);
    }

    internal void PasteText(ClipItem item, string text)
    {
        if (text != item.Text)
        {
            item = History.Add(ClipItem.FromText(text, "clip polish", DateTimeOffset.Now));
        }

        Paste(item, plain: true);
    }

    internal void TogglePin(ClipItem item)
    {
        if (!History.CanPin(item))
        {
            Toast($"ピンは合わせて {History.MaxPinnedBytes / 1024 / 1024} MB までです。使わないピンを外してください");
            return;
        }

        History.SetPinned(item, !item.Pinned);
        Toast(item.Pinned ? "ピン留めしました。電源を切っても残ります" : "ピンを外しました");
    }

    internal void Delete(ClipItem item)
    {
        var (before, count) = (_undo, _deleted + 1);
        var restore = History.Remove(item);
        void Undo()
        {
            Pick.Prefer(item);
            restore();
        }

        if (count == 1 || before is null)
        {
            Toast(item.Pinned ? "ピンを消しました" : "履歴から消しました", Undo);
            _deleted = 1;
            return;
        }

        Toast($"{count}件消しました", () =>
        {
            before();
            Undo();
        });
        _deleted = count;
    }

    internal void ClearHistory()
    {
        var (count, undo) = History.ClearUnpinned();
        if (count == 0)
        {
            Toast("消す履歴はありません");
        }
        else
        {
            Toast($"履歴を{count}件消しました。ピンは残っています", undo);
        }
    }

    internal void Toast(string text, Action? undo = null)
    {
        ToastText.Text = text;
        _undo = undo;
        _deleted = 0;
        ToastUndo.Visibility = undo is null ? Visibility.Collapsed : Visibility.Visible;
        ToastBox.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(undo is null ? 2.8 : 6);
        _toastTimer.Start();
    }

    internal void ApplyLook()
    {
        var dark = Settings.Look == Look.Dark || (Settings.Look == Look.Auto && Backdrop.WindowsIsDark());
        Backdrop.SetDark(_handle, dark);
        Theme.Apply(Application.Current.Resources, dark, _glassWorks ? Settings.Glass / 100.0 : 1);
    }

    /// <summary>途中の編集と、「元に戻す」で戻せるものを捨てる。</summary>
    internal void ForgetDrafts()
    {
        HideToast();
        if (_mode is Mode.Crop or Mode.Words)
        {
            Switch(Mode.Pick);
        }

        Crop.KeepDrafts(_ => false);
        Words.KeepDrafts(_ => false);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible && _mode == Mode.Pick)
        {
            HidePanel();
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 では隠すだけにする。終了はトレイから
        if (!Application.Current.Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            HidePanel();
        }

        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        // 日本語の変換中のキーは、変換のほうに任せる
        if (e.Key == Key.ImeProcessed)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // 押しっぱなしで次々に消えたり、切り抜いた勢いで貼ってしまったりしないようにする
        if (_pasting || (e.IsRepeat && _mode != Mode.Words && key is (Key.Enter or Key.Delete)))
        {
            e.Handled = true;
            return;
        }

        var mods = Keyboard.Modifiers;
        if (key == Key.OemComma && mods == ModifierKeys.Control && _mode == Mode.Pick)
        {
            ShowSettings();
            e.Handled = true;
            return;
        }

        e.Handled = _mode switch
        {
            Mode.Pick => Pick.OnKey(key, mods),
            Mode.Crop => Crop.OnKey(key, mods),
            Mode.Words => Words.OnKey(key, mods),
            _ => Options.OnKey(key),
        };
    }

    private void HidePanel()
    {
        HideToast();
        Hide();
        Switch(Mode.Pick);

        // 隠れている間に消した履歴の中身を、画面の部品が抱え続けないようにする
        Pick.Release();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        _undo = null;
        _deleted = 0;
        ToastBox.Visibility = Visibility.Collapsed;
    }

    private void OnHistoryChanged()
    {
        var alive = History.Items.Select(i => i.Id).ToHashSet();
        Crop.KeepDrafts(alive.Contains);
        Words.KeepDrafts(alive.Contains);
        Images.KeepThumbs(alive.Contains);
        if (IsVisible && _mode == Mode.Pick)
        {
            Pick.Refresh();
        }
    }

    private void Switch(Mode mode)
    {
        if (_mode != mode)
        {
            Crop.Release();
            Words.Release();
        }

        _mode = mode;
        Pick.Visibility = Show(Mode.Pick);
        Crop.Visibility = Show(Mode.Crop);
        Words.Visibility = Show(Mode.Words);
        Options.Visibility = Show(Mode.Options);
        if (IsVisible)
        {
            Place();
        }

        Visibility Show(Mode m) => m == mode ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BringUp()
    {
        Place();
        Show();
        Place();
        Activate();
        Native.SetForegroundWindow(_handle);
        switch (_mode)
        {
            case Mode.Pick:
                Pick.FocusSearch();
                break;
            case Mode.Crop:
                Crop.Focus();
                break;
            case Mode.Words:
                Words.FocusEditor();
                break;
        }
    }

    private void Place()
    {
        var (width, height) = _mode switch
        {
            Mode.Crop => (940, 720),
            Mode.Words => (680, 600),
            Mode.Options => (470, 600),
            _ => (430, 600),
        };
        Native.GetWindowRect(_handle, out var now);
        var (x, y) = _mode == Mode.Pick ? _mouse
            : _moved.TryGetValue(_mode, out var m) ? m
            : IsVisible ? (now.Left, now.Top)
            : _mouse;
        if (_mode == Mode.Pick && Settings.Place == PanelPlace.Caret && _caret is { } at)
        {
            (x, y) = (at.X, at.Y);
        }

        var (area, scale) = Native.ScreenAt(x, y);
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        var rect = _mode switch
        {
            Mode.Pick when Settings.Place == PanelPlace.Caret && _caret is { } c => Placement.NearCaret(c, w, h, area, scale),
            Mode.Pick => Placement.NearMouse(x, y, w, h, area, _caret, scale),
            Mode.Crop or Mode.Words when !_moved.ContainsKey(_mode) => Placement.Center(w, h, area, scale),
            _ => Placement.KeepAt(x, y, w, h, area, scale),
        };

        // 拡大率の違う画面へ移ると WPF が大きさを直すので、直った後にもう一度合わせる
        for (var i = 0; i < 2; i++)
        {
            Native.SetWindowPos(_handle, IntPtr.Zero, rect.X, rect.Y, rect.Width, rect.Height, 0x0014);
        }
    }

    private void OnGrab(object sender, MouseButtonEventArgs e)
    {
        for (var o = e.OriginalSource as DependencyObject; o is Visual; o = VisualTreeHelper.GetParent(o))
        {
            if (o is ButtonBase or TextBoxBase or System.Windows.Controls.ListBoxItem or System.Windows.Controls.Slider)
            {
                return;
            }
        }

        DragMove();
        if (_mode != Mode.Pick)
        {
            Native.GetWindowRect(_handle, out var r);
            _moved[_mode] = (r.Left, r.Top);
        }
    }
}
