using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
        Fill,
        Options,
    }

    /// <summary>これより長い文字は、入力欄に入れると固まってしまう。</summary>
    private const int MaxEditLength = 1_000_000;

    private readonly IntPtr _handle;
    private readonly bool _glassWorks;
    private readonly DispatcherTimer _toastTimer = new();
    private readonly Dictionary<Mode, (int X, int Y)> _moved = [];
    private Mode _mode = Mode.Pick;

    /// <summary>変数を埋める画面を、磨く画面から開いた。戻るときはそちらへ戻る。</summary>
    private bool _fillFromWords;

    /// <summary>変数を埋めずに貼るときに、書式も落とす。</summary>
    private bool _fillPlain;
    private IPasteTarget? _target;
    private (int X, int Y) _mouse;
    private RectI? _caret;
    private Action? _undo;

    /// <summary>通知が出ている間に続けて消した数。まとめて元に戻せるようにする。</summary>
    private int _deleted;

    /// <summary>貼っている途中。キーを受け付けない。</summary>
    private bool _pasting;

    /// <summary>いま出ているヒント。</summary>
    private ToolTip? _hint;

    /// <summary>ポインタが乗っている、ヒントを持つボタン。</summary>
    private FrameworkElement? _hintOwner;

    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>手で大きさを変え始める前の大きさ。</summary>
    private PanelSize _sizeBefore = new(0, 0);

    /// <summary>ウィンドウを動かすつもりかもしれない押し始めの場所。</summary>
    private Point? _grab;

    /// <summary>貼っても、ほかの窓に移っても閉じない。</summary>
    private bool _stay;

    /// <summary>一覧の場所。開いたままにするか手で動かしたら決まり、開き直すと忘れる。</summary>
    private (int X, int Y)? _home;

    /// <summary>履歴の先頭。新しいコピーが入ったことに気づくために覚えておく。</summary>
    private Guid? _newest;

    private readonly DispatcherTimer _pictureTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    // 標準のヒントは出さない。代わりは WatchHint。このイベントは親へ伝わらないので、部品ごとに受ける
    static PanelWindow() => EventManager.RegisterClassHandler(
        typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((_, e) => e.Handled = true));

    internal PanelWindow(Shell shell)
    {
        Shell = shell;
        InitializeComponent();
        Pick.Attach(this);
        Crop.Attach(this);
        Words.Attach(this);
        Fill.Attach(this);
        Options.Attach(this);
        _handle = new WindowInteropHelper(this).EnsureHandle();

        // うしろを透かすため、WPF が塗る下地を透明にする
        HwndSource.FromHwnd(_handle)!.CompositionTarget!.BackgroundColor = Colors.Transparent;

        // 標準の閉じるボタンがガラスの上に透けて出るので、外す (WS_SYSMENU)
        Native.SetWindowLongPtr(_handle, -16, Native.GetWindowLongPtr(_handle, -16) & ~0x80000);

        // Alt+Tab の一覧に出さない (WS_EX_TOOLWINDOW)
        Native.SetWindowLongPtr(_handle, -20, Native.GetWindowLongPtr(_handle, -20) | 0x80);
        _glassWorks = Backdrop.Apply(_handle);
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);
        _pictureTimer.Tick += (_, _) => BackInPicture();
        ApplyLook();
        shell.History.Changed += OnHistoryChanged;
        _toastTimer.Tick += (_, _) => HideToast();
        ToastUndo.Click += (_, _) =>
        {
            var undo = _undo;
            HideToast();
            undo?.Invoke();
        };
        _hintTimer.Tick += (_, _) => ShowHint();
        PreviewMouseMove += (_, e) => WatchHint(e.OriginalSource as DependencyObject);
        MouseLeave += (_, _) => WatchHint(null);
        PreviewMouseDown += (_, _) => CloseHint();
        IsVisibleChanged += (_, _) => WatchHint(null);
        Glass.MouseLeftButtonDown += OnGrab;
        Glass.PreviewMouseMove += OnGrabMove;
        Glass.PreviewMouseLeftButtonUp += (_, _) => EndGrab();
    }

    internal Shell Shell { get; }

    internal History History => Shell.History;

    internal Settings Settings => Shell.Settings;

    internal void Open(IPasteTarget target)
    {
        if (IsVisible && (_stay || _mode != Mode.Pick))
        {
            // 開いたままか、磨いている途中なら、続きのまま貼り先だけ新しくする
            if (target.Exists)
            {
                _target = target;
            }

            if (_mode == Mode.Pick)
            {
                // ほかの窓に隠れていたり離れていたりするので、手元に呼び寄せる
                Aim(target);
            }

            BringUp();
            return;
        }

        _target = target;
        Aim(target);
        History.Expire(DateTimeOffset.Now, Settings.Keep);
        HideToast();
        Switch(Mode.Pick);
        Pick.Reset();
        BringUp();
    }

    /// <summary>次に置く場所を、いまのポインタか入力位置のそばに決める。</summary>
    private void Aim(IPasteTarget target)
    {
        _caret = target.Caret;
        Native.GetCursorPos(out var p);
        _mouse = (p.X, p.Y);
        _home = null;
        _moved.Clear();
    }

    /// <summary>パネルが前にあるときに、開くキーをもう一度押した。</summary>
    internal void OnHotkeyWhileOpen()
    {
        if (_mode == Mode.Pick)
        {
            Dismiss();
        }
    }

    /// <summary>何も貼らずに元のアプリに戻る。開いたままにしているときは、閉じずに戻る。</summary>
    internal void Dismiss()
    {
        if (_stay)
        {
            _target?.Latest().TakeFocus();
            return;
        }

        _target?.TakeFocus();
        HidePanel();
    }

    /// <summary>開いたままにしていても閉じる。</summary>
    internal void ClosePanel()
    {
        SetStay(false);
        Dismiss();
    }

    internal bool Stay => _stay;

    internal void SetStay(bool on)
    {
        if (_stay == on)
        {
            return;
        }

        _stay = on;

        // 出したままの間は、ふつうの窓と同じように、ほかの窓の後ろへ回れるようにする
        Topmost = !on;
        if (on)
        {
            Native.GetWindowRect(_handle, out var r);
            _home = (r.Left, r.Top);
            Toast("開いたままにします。貼っても閉じません");
        }
        else
        {
            _target = _target?.Latest();
        }

        Pick.ShowStay(on);
    }

    /// <summary>撮影のアプリを呼べなかったときに、選び直す所を見せる。</summary>
    internal void ShowCaptureSettings(string problem)
    {
        ShowSettings();
        Options.ShowCaptureApp();
        Toast(problem);
    }

    /// <summary>今の画面を撮る前に、写り込まないようにする。</summary>
    /// <returns>見えているものを変えたら true。画面に出るまで少しかかる。</returns>
    internal bool LeavePicture()
    {
        if (!IsVisible)
        {
            return false;
        }

        if (!_stay && _mode is (Mode.Pick or Mode.Options))
        {
            HidePanel();
            return true;
        }

        // 見えたまま、撮った画像にだけ写らないようにする (WDA_EXCLUDEFROMCAPTURE)
        Native.SetWindowDisplayAffinity(_handle, 0x11);
        _pictureTimer.Stop();
        _pictureTimer.Start();
        return true;
    }

    internal void UpdateTimes()
    {
        if (IsVisible && _mode == Mode.Pick)
        {
            Pick.UpdateTimes();
        }
    }

    internal void BackToPick()
    {
        if (_mode == Mode.Words && Words.Rescue())
        {
            Toast("元の項目が履歴から消えていたので、直した文字を新しく残しました");
        }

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

    /// <summary>一覧で選んだものを貼る。変数の付いた定型文なら、先に変数を埋める。</summary>
    internal void Send(ClipItem item, bool plain)
    {
        if (item.IsTemplate)
        {
            FillAndPaste(item, item.Text, plain);
        }
        else
        {
            Paste(item, plain);
        }
    }

    private void FillAndPaste(ClipItem item, string text, bool plain)
    {
        HideToast();
        if (Snippet.Fields(text).Count == 0)
        {
            PasteFilled(Snippet.Fill(text, new Dictionary<string, string>(), DateTime.Now));
            return;
        }

        (_fillFromWords, _fillPlain) = (_mode == Mode.Words, plain);
        Switch(Mode.Fill);
        Fill.Load(item, text);
    }

    internal void BackFromFill()
    {
        if (_fillFromWords)
        {
            Switch(Mode.Words);
            Words.FocusEditor();
        }
        else
        {
            BackToPick();
        }
    }

    /// <summary>変数の印も、書いてあるとおりに貼る。一覧から来たなら、書式も元のまま。</summary>
    internal void PasteUnfilled(ClipItem item, string text)
    {
        if (_fillFromWords)
        {
            PasteRaw(item, text);
        }
        else
        {
            Paste(item, _fillPlain);
        }
    }

    /// <summary>変数を埋めた文を貼る。履歴にも残る。</summary>
    internal void PasteFilled(string text)
    {
        if (text.Length == 0)
        {
            Toast("貼る文字がありません");
            return;
        }

        Paste(History.Add(ClipItem.FromText(text, "定型文", DateTimeOffset.Now)), plain: true);
    }

    internal async void Paste(ClipItem item, bool plain)
    {
        var target = _stay ? _target?.Latest() : _target;
        if (target is null || _pasting)
        {
            return;
        }

        _pasting = true;
        PasteResult result;
        try
        {
            result = await target.PasteAsync(item, plain, () => LeaveAfter(item));
        }
        finally
        {
            _pasting = false;
        }

        switch (result)
        {
            case PasteResult.Elevated:
                Tell("管理者権限のアプリには貼れません。クリップボードに入れたので、Ctrl+V で貼ってください。");
                break;
            case PasteResult.NoTarget:
                Tell("クリップボードに入れました。貼りたい所で Ctrl+V を押してください。");
                break;
            case PasteResult.ClipboardBusy:
                Toast("ほかのアプリがクリップボードを使っていて、貼れませんでした。もう一度試してください");
                break;
        }
    }

    /// <summary>貼り先に移る。開いたままなら、磨く画面からは一覧に戻しておく。</summary>
    private void LeaveAfter(ClipItem item)
    {
        if (!_stay)
        {
            HidePanel();
        }
        else if (_mode != Mode.Pick)
        {
            Switch(Mode.Pick);
            Pick.Prefer(item);
            Pick.Refresh();
        }
    }

    /// <summary>パネルが見えていればその中で、見えていなければトレイから知らせる。</summary>
    private void Tell(string message)
    {
        if (IsVisible)
        {
            Toast(message);
        }
        else
        {
            Shell.Say(message);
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
        // コピーした文に元からあった {{ }} では聞かない。定型文か、磨いている間に変数を書き足したときだけ聞く
        if (Snippet.HasVariables(text) && (item.Pinned || Snippet.Adds(text, item.Text)))
        {
            FillAndPaste(item, text, plain: true);
        }
        else
        {
            PasteRaw(item, text);
        }
    }

    private void PasteRaw(ClipItem item, string text)
    {
        if (text != item.Text)
        {
            item = History.Add(ClipItem.FromText(text, "clip polish", DateTimeOffset.Now));
        }

        Paste(item, plain: true);
    }

    /// <summary>磨いた文を定型文として残す。ピンを磨いていたなら、それを上書きする。</summary>
    internal void KeepSnippet(ClipItem item, string text)
    {
        var snippet = ClipItem.FromSnippet(text, DateTimeOffset.Now, item.Pinned ? item : null);
        if (!item.Pinned && History.Items.Any(i => i.Pinned && i.Hash == snippet.Hash))
        {
            Toast("同じ定型文がもうあります");
            return;
        }

        if (!History.Fits(snippet))
        {
            Toast(PinsAreFull);
            return;
        }

        if (!item.Pinned)
        {
            History.AddPin(snippet);
            Toast("定型文に保存しました。ピン留めの中にあります");
            return;
        }

        if (!History.Replace(snippet))
        {
            Toast("このピンはもうありません");
            return;
        }

        Words.Follow(snippet);
        Fill.Forget(snippet.Id);
        Toast("定型文を上書きしました", () =>
        {
            if (History.Replace(item))
            {
                Words.Follow(item);
                Fill.Forget(item.Id);
            }
        });
    }

    private static string PinsAreFull => $"ピンは合わせて {History.MaxPinnedBytes / 1024 / 1024} MB までです。使わないピンを外してください";

    internal void TogglePin(ClipItem item)
    {
        if (!History.CanPin(item))
        {
            Toast(PinsAreFull);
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
        if (_mode is Mode.Crop or Mode.Words or Mode.Fill)
        {
            Switch(Mode.Pick);
            if (IsVisible && !IsActive && !_stay)
            {
                // ほかの窓を使っている間は一覧を出しておかない
                HidePanel();
            }
        }

        Crop.KeepDrafts(_ => false);
        Words.KeepDrafts(_ => false);
        Fill.KeepDrafts(_ => false);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible && _mode == Mode.Pick && !_stay)
        {
            HidePanel();
        }
        else if (IsVisible)
        {
            Repaint();
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 では隠すだけにする。終了はトレイから
        if (!Application.Current.Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            SetStay(false);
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
        if (_pasting || (e.IsRepeat && key == Key.Tab && _mode == Mode.Words) || (e.IsRepeat && _mode != Mode.Words
            && (key == Key.Enter || (key == Key.Delete && _mode != Mode.Fill) || (key == Key.K && Keyboard.Modifiers == ModifierKeys.Alt))))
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
            Mode.Words => Words.OnKey(key, mods, e.IsRepeat),
            Mode.Fill => Fill.OnKey(key, mods),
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
        Fill.KeepDrafts(alive.Contains);
        Images.KeepThumbs(alive.Contains);
        BackInPicture();
        var newest = History.Items.FirstOrDefault(i => !i.Pinned)?.Id;
        var added = newest != _newest && (_newest is not { } old || alive.Contains(old));
        _newest = newest;
        if (!IsVisible || _mode != Mode.Pick)
        {
            return;
        }

        if (added && !IsActive)
        {
            // 開いたままで、ほかのアプリでコピーしたとき。前の検索に隠れないよう、開き直したのと同じ状態にする
            Pick.Reset();
        }
        else
        {
            Pick.Refresh();
        }
    }

    /// <summary>撮った画像に写らない状態をやめる。</summary>
    private void BackInPicture()
    {
        if (_pictureTimer.IsEnabled)
        {
            _pictureTimer.Stop();
            Native.SetWindowDisplayAffinity(_handle, 0);
        }
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_NCACTIVATE:
                // ほかの窓に移っても、すりガラスが不透明に変わらないよう、前にいるときの見た目を保つ
                handled = true;
                return Native.DefWindowProc(hwnd, msg, 1, -1);
            case Native.WM_NCHITTEST when EdgeAt((short)lParam, (short)((long)lParam >> 16)) is var edge and not 0:
                handled = true;
                return edge;
            case Native.WM_ENTERSIZEMOVE:
                _sizeBefore = SizeNow();
                break;
            case Native.WM_EXITSIZEMOVE:
                RememberBounds();
                break;
        }

        return IntPtr.Zero;
    }

    /// <summary>ウィンドウの端なら、大きさを変える向き(HTLEFT など)。端でなければ 0。</summary>
    private int EdgeAt(int x, int y)
    {
        Native.GetWindowRect(_handle, out var r);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;

        // 上の端は、つかんで動かす所を狭めないよう薄くする
        double side = 6 * scale, top = 4 * scale, corner = 14 * scale;
        bool onLeft = x < r.Left + side, onRight = x >= r.Right - side, onTop = y < r.Top + top, onBottom = y >= r.Bottom - side;
        if (!onLeft && !onRight && !onTop && !onBottom)
        {
            return 0;
        }

        bool left = x < r.Left + corner, right = x >= r.Right - corner, up = y < r.Top + corner, down = y >= r.Bottom - corner;
        return (left, right, up, down) switch
        {
            (true, _, true, _) => 13,
            (_, true, true, _) => 14,
            (true, _, _, true) => 16,
            (_, true, _, true) => 17,
            _ => onLeft ? 10 : onRight ? 11 : onTop ? 12 : 15,
        };
    }

    private PanelSize SizeNow()
    {
        Native.GetWindowRect(_handle, out var r);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new PanelSize((int)Math.Round((r.Right - r.Left) / scale), (int)Math.Round((r.Bottom - r.Top) / scale));
    }

    /// <summary>手で動かしたり大きさを変えたりした結果を覚える。大きさは、次に開いたときも使う。</summary>
    private void RememberBounds()
    {
        Native.GetWindowRect(_handle, out var r);
        if (_mode == Mode.Pick)
        {
            _home = (r.Left, r.Top);
        }
        else
        {
            _moved[_mode] = (r.Left, r.Top);
        }

        // 拡大率の違う画面へ動かすと、丸めで1画素ほど変わることがある
        var now = SizeNow();
        bool wider = Math.Abs(now.Width - _sizeBefore.Width) > 1, taller = Math.Abs(now.Height - _sizeBefore.Height) > 1;
        if (wider || taller)
        {
            // 小さな画面に合わせて縮んでいることがあるので、変えた向きだけを覚える
            var wanted = Wanted();
            Settings.Sizes[_mode.ToString()] = new PanelSize(wider ? now.Width : wanted.Width, taller ? now.Height : wanted.Height);
            Shell.SaveSettings();
        }
    }

    private void Switch(Mode mode)
    {
        if (_mode != mode)
        {
            Crop.Release();
            Fill.Release();

            // 変数を埋めている間は、戻ったときに続きから直せるよう、磨く画面をそのままにしておく
            if (!(mode == Mode.Fill && _mode == Mode.Words) && !(mode == Mode.Words && _mode == Mode.Fill))
            {
                Words.Release();
            }
        }

        _mode = mode;

        // 文字を磨く画面は下に道具が並ぶので、通知は上に出す
        ToastBox.VerticalAlignment = mode == Mode.Words ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        Pick.Visibility = Show(Mode.Pick);
        Crop.Visibility = Show(Mode.Crop);
        Words.Visibility = Show(Mode.Words);
        Fill.Visibility = Show(Mode.Fill);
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
        Repaint();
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
            case Mode.Fill:
                Fill.FocusAgain();
                break;
        }
    }

    /// <summary>
    /// 全体を描き直させる。出した直後の絵が画面に届かず、後から変わった所だけが描かれたことが
    /// 自動テストで1度あったので、出すときと離れるときに、すぐ後と少し後の2回行う。
    /// </summary>
    private async void Repaint()
    {
        Native.RedrawWindow(_handle, IntPtr.Zero, IntPtr.Zero, 1);
        await Task.Delay(100);
        Native.RedrawWindow(_handle, IntPtr.Zero, IntPtr.Zero, 1);
    }

    /// <summary>いまの画面の大きさ。手で変えていれば、その大きさ。</summary>
    private PanelSize Wanted() => Settings.Sizes.GetValueOrDefault(_mode.ToString()) ?? _mode switch
    {
        Mode.Crop => new PanelSize(940, 720),
        Mode.Words => new PanelSize(680, 600),
        Mode.Options or Mode.Fill => new PanelSize(470, 600),
        _ => new PanelSize(430, 600),
    };

    private void Place()
    {
        var (width, height) = Wanted();
        Native.GetWindowRect(_handle, out var now);
        var (x, y) = _mode == Mode.Pick ? _home ?? _mouse
            : _moved.TryGetValue(_mode, out var m) ? m
            : IsVisible ? (now.Left, now.Top)
            : _mouse;
        if (_mode == Mode.Pick && _home is null && Settings.Place == PanelPlace.Caret && _caret is { } at)
        {
            (x, y) = (at.X, at.Y);
        }

        var (area, scale) = Native.ScreenAt(x, y);

        // これより小さくはできない大きさ。小さな画面では、画面に収まるほうを優先する
        var (minWidth, minHeight) = _mode switch
        {
            Mode.Crop => (620, 420),
            Mode.Words => (480, 440),
            Mode.Options => (420, 320),
            _ => (360, 320),
        };
        MinWidth = Math.Min(minWidth, area.Width / scale - 24);
        MinHeight = Math.Min(minHeight, area.Height / scale - 24);
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        var rect = _mode switch
        {
            Mode.Pick when _home is not null => Placement.KeepAt(x, y, w, h, area, scale),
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

    /// <summary>
    /// ヒントを自分で出す。標準のままだと、となりのボタンへ移ったときに前のヒントが残ったり、
    /// 次のヒントがすぐ出たりする。どのボタンでも、乗ってから1秒たつまで出さない。
    /// </summary>
    private void WatchHint(DependencyObject? over)
    {
        while (over is not null and not FrameworkElement { ToolTip: string })
        {
            over = over is Visual ? VisualTreeHelper.GetParent(over) : LogicalTreeHelper.GetParent(over);
        }

        if (over == _hintOwner)
        {
            return;
        }

        CloseHint();
        _hintOwner = (FrameworkElement?)over;
        if (_hintOwner is not null)
        {
            _hintTimer.Start();
        }
    }

    private void ShowHint()
    {
        CloseHint();
        if (_hintOwner is { IsVisible: true, IsMouseOver: true, ToolTip: string text } owner)
        {
            // 2行目があれば、名前を太くして説明と分ける
            var lines = text.Split('\n', 2);
            var content = new TextBlock { Text = lines[0] };
            if (lines.Length > 1)
            {
                content.Text = "";
                content.Inlines.Add(new Run(lines[0]) { FontWeight = FontWeights.SemiBold });
                content.Inlines.Add(new LineBreak());
                content.Inlines.Add(new Run(lines[1]));
            }

            _hint = new ToolTip { Content = content, PlacementTarget = owner, Placement = PlacementMode.Mouse, IsOpen = true };
        }
    }

    private void CloseHint()
    {
        _hintTimer.Stop();
        if (_hint is not null)
        {
            _hint.IsOpen = false;
            _hint = null;
        }
    }

    /// <summary>ボタンや行のない所を押した。そのまま動かせばウィンドウが付いてくる。</summary>
    private void OnGrab(object sender, MouseButtonEventArgs e)
    {
        for (var o = e.OriginalSource as DependencyObject; o is Visual; o = VisualTreeHelper.GetParent(o))
        {
            if (o is ButtonBase or TextBoxBase or ListBoxItem or Slider)
            {
                return;
            }
        }

        StartGrab(e);
        Glass.CaptureMouse();
    }

    /// <summary>ここから動かし始めるかもしれない。少し動くまでは、ただのクリックとして扱う。</summary>
    internal void StartGrab(MouseEventArgs e) => _grab = e.GetPosition(this);

    private void OnGrabMove(object sender, MouseEventArgs e)
    {
        if (_grab is not { } from)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndGrab();
            return;
        }

        var by = e.GetPosition(this) - from;
        if (Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _grab = null;
        Mouse.Capture(null);
        e.Handled = true;
        DragMove();
    }

    private void EndGrab()
    {
        _grab = null;
        Glass.ReleaseMouseCapture();
    }
}
