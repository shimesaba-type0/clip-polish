using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
using ClipPolish.Core;
using ClipPolish.Win32;
using Microsoft.Win32;

namespace ClipPolish;

/// <summary>部品をつなぐ所。履歴・設定・ホットキー・パネル・トレイを1つずつ持つ。</summary>
internal sealed class Shell : IDisposable
{
    private const int OpenId = 1;
    private const int CaptureId = 2;
    private const int DelayedId = 3;
    private const int CancelId = 4;

    private readonly string _settingsPath;
    private readonly PinFile _pins;
    private readonly MessageWindow _window = new();
    private readonly RecentApps _recent = new();
    private bool _capturing;

    /// <summary>撮るまで待っている間だけある。</summary>
    private CountdownWindow? _countdown;
    private readonly ClipboardWriter _writer;
    private readonly ClipboardRecorder _recorder;
    private readonly Tray _tray;
    private readonly PanelWindow _panel;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly List<string> _notes = [];

    public Shell(string folder)
    {
        _settingsPath = Path.Combine(folder, "settings.json");
        Settings = LoadSettings();
        _pins = new PinFile(Path.Combine(folder, "pins.dat"), Protect, Unprotect);
        var (pins, broken) = _pins.Load();
        if (broken is not null)
        {
            _notes.Add($"ピンを読めませんでした。元のファイルは {Path.GetFileName(broken)} という名前で残しています。");
        }

        History.LoadPins(pins);
        History.PinsChanged += SavePins;
        _writer = new ClipboardWriter(_window);
        _recorder = new ClipboardRecorder(_window, History, Settings);
        _recorder.Missed += Say;
        _panel = new PanelWindow(this);
        _tray = new Tray(this);
        _clock.Tick += (_, _) =>
        {
            History.Expire(DateTimeOffset.Now, Settings.Keep);
            _panel.UpdateTimes();
        };
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public History History { get; } = new();

    public Settings Settings { get; }

    public void Start(bool quiet)
    {
        _clock.Start();
        var failed = RegisterHotkeys();
        if (!_window.Listening)
        {
            _notes.Add("コピーを見張れません。clip polish を起動し直してください。");
        }

        if (failed.Count > 0)
        {
            _notes.Add($"{string.Join("、", failed)} は、ほかのアプリが使っています。設定で別のキーに変えられます。");
        }

        if (_notes.Count > 0)
        {
            Say(string.Join("\n", _notes));
        }
        else if (!quiet)
        {
            Say($"動き始めました。コピーしてから {Settings.OpenKey} で開けます。");
        }
    }

    /// <returns>登録できなかったキー。</returns>
    public List<string> RegisterHotkeys()
    {
        var failed = new List<string>();
        foreach (var (id, text, action) in new (int, string, Action)[]
        {
            (OpenId, Settings.OpenKey, OnOpenKey),
            (CaptureId, Settings.CaptureKey, () => OnCaptureKey(Capture)),
            (DelayedId, Settings.DelayedCaptureKey, () => OnCaptureKey(CaptureLater)),
        })
        {
            if (!Hotkey.TryParse(text, out var key) || !_window.Register(id, key, action))
            {
                failed.Add(text);
            }
        }

        return failed;
    }

    public void SuspendHotkeys()
    {
        _window.Unregister(OpenId);
        _window.Unregister(CaptureId);
        _window.Unregister(DelayedId);
    }

    public void OpenPanel() => _panel.Open(ForegroundApp.Front(_recent, _writer));

    public void OpenSettings()
    {
        OpenPanel();
        _panel.ShowSettings();
    }

    /// <summary>すぐ撮る。</summary>
    public void Capture() => CaptureAfter(0);

    /// <summary>設定した秒数だけ待ってから撮る。</summary>
    public void CaptureLater() => CaptureAfter(Settings.CaptureDelaySeconds);

    /// <summary>パネルのボタンから撮る。使っていたアプリに戻してから始める。</summary>
    public void CaptureFromPanel(int seconds)
    {
        _panel.Dismiss();
        CaptureAfter(seconds, leaving: true);
    }

    /// <summary>撮影のキー。待っている間にもう一度押すと、撮るのをやめる。</summary>
    private void OnCaptureKey(Action capture)
    {
        if (_countdown is { } waiting)
        {
            waiting.Cancel();
        }
        else
        {
            capture();
        }
    }

    /// <param name="leaving">画面から消えたばかりの、写ってほしくないものがある。</param>
    private async void CaptureAfter(int seconds, bool leaving = false)
    {
        _countdown?.Cancel();

        // 起動を待っている間に押されたぶんは数えない
        if (_capturing)
        {
            return;
        }

        // 呼べないとわかっているなら、待たせずに知らせる
        if (seconds > 0 && ClipPolish.Capture.Missing(Settings) is null)
        {
            var countdown = new CountdownWindow(seconds);
            _countdown = countdown;
            var ready = ClipPolish.Capture.PrepareAsync(Settings);
            var wait = countdown.RunAsync();

            // 残り秒数はフォーカスを取らないので、待っている間だけ Esc を預かる。使えなくても、ほかのやめ方は残る
            if (_window.Register(CancelId, new Hotkey(HotkeyModifiers.None, 0x1B), () => _countdown?.Cancel()))
            {
                countdown.OfferEscape();
            }

            var finished = await wait;
            if (_countdown == countdown)
            {
                // 撮影アプリも Esc を使うので、始める前に必ず返す
                _window.Unregister(CancelId);
                _countdown = null;
            }

            if (!finished)
            {
                return;
            }

            _capturing = true;
            await ready;
            leaving = true;
        }

        _capturing = true;
        leaving |= _panel.LeavePicture();
        if (leaving)
        {
            // 消したものが、画面からも消えるのを待つ
            await Task.Delay(200);
        }

        var problem = await ClipPolish.Capture.StartAsync(Settings);
        _capturing = false;
        if (problem is not null)
        {
            // 通知は見落としやすいので、直す所をそのまま開く
            OpenPanel();
            _panel.ShowCaptureSettings(problem);
        }
    }

    public void TogglePause()
    {
        _recorder.Paused = !_recorder.Paused;
        _tray.ShowPaused(_recorder.Paused);
        Say(_recorder.Paused ? "記録を止めました。コピーしても履歴に残りません。" : "記録を再開しました。");
    }

    public void ClearFromTray()
    {
        _recorder.Cancel();
        var (count, _) = History.ClearUnpinned();
        Say(count > 0 ? $"履歴を{count}件消しました。ピンは残っています。" : "消す履歴はありません。");
    }

    public void SaveSettings()
    {
        try
        {
            AtomicFile.Write(_settingsPath, System.Text.Encoding.UTF8.GetBytes(Settings.ToJson()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say("設定を保存できませんでした。");
        }
    }

    public void Say(string message) => _tray.Say(message);

    public void Quit() => Application.Current.Shutdown();

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _clock.Stop();
        _recent.Dispose();
        _tray.Dispose();
        _window.Dispose();
    }

    private static byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);

    private static byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);

    private void OnOpenKey()
    {
        if (_panel.IsVisible && _panel.IsActive)
        {
            _panel.OnHotkeyWhileOpen();
        }
        else
        {
            OpenPanel();
        }
    }

    private Settings LoadSettings()
    {
        try
        {
            return File.Exists(_settingsPath) ? Settings.Parse(File.ReadAllText(_settingsPath)) : new Settings();
        }
        catch (System.Text.Json.JsonException)
        {
            File.Move(_settingsPath, _settingsPath + ".unreadable", overwrite: true);
            _notes.Add("設定を読めなかったので、最初の状態に戻しました。");
            return new Settings();
        }
    }

    private void SavePins()
    {
        try
        {
            _pins.Save(History.Items);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Say("ピンを保存できませんでした。終了するとピンの変更が消えます。");
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => _countdown?.Cancel());
        }

        if (e.Reason == SessionSwitchReason.SessionLock && Settings.ClearOnLock)
        {
            ClearNow();
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend && Settings.ClearOnSleep)
        {
            ClearNow();
        }
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            Application.Current?.Dispatcher.BeginInvoke(_panel.ApplyLook);
        }
    }

    /// <summary>眠る前に終わらせたいので、終わるまで待つ。</summary>
    private void ClearNow() => Application.Current?.Dispatcher.Invoke(() =>
    {
        _recorder.Cancel();
        _panel.ForgetDrafts();
        History.ClearUnpinned();
    });
}
