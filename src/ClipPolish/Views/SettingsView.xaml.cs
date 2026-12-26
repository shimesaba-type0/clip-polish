using System.IO;
using System.Reflection;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ClipPolish.Core;
using Microsoft.Win32;

namespace ClipPolish.Views;

/// <summary>設定。変えたらすぐ効いて、すぐ保存する。</summary>
public partial class SettingsView : UserControl
{
    private PanelWindow _panel = null!;

    /// <summary>今の値を画面に入れている間は、変わった知らせを無視する。</summary>
    private bool _loading;

    public SettingsView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => _panel.BackToPick();
        ClearButton.Click += (_, _) => _panel.ClearHistory();
        GlassSlider.Minimum = Settings.GlassMin;
        GlassSlider.Maximum = Settings.GlassMax;
        GlassSlider.ValueChanged += (_, _) => Change(s => s.Glass = (int)GlassSlider.Value);
        LockCheck.Click += (_, _) => Change(s => s.ClearOnLock = LockCheck.IsChecked == true);
        SleepCheck.Click += (_, _) => Change(s => s.ClearOnSleep = SleepCheck.IsChecked == true);
        AutostartCheck.Click += (_, _) => ChangeAutostart();
        ExcludedBox.TextChanged += (_, _) => Change(s =>
            s.ExcludedApps = [.. ExcludedBox.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)]);
        Setup(OpenKeyBox, s => s.OpenKey, (s, v) => s.OpenKey = v);
        Setup(CaptureKeyBox, s => s.CaptureKey, (s, v) => s.CaptureKey = v);
        Setup(DelayedKeyBox, s => s.DelayedCaptureKey, (s, v) => s.DelayedCaptureKey = v);
        DelayBox.TextChanged += (_, _) => Change(s =>
        {
            if (int.TryParse(DelayBox.Text, out var seconds))
            {
                s.CaptureDelaySeconds = Math.Clamp(seconds, 1, 30);
            }
        });
        DelayBox.LostKeyboardFocus += (_, _) => DelayBox.Text = _panel.Settings.CaptureDelaySeconds.ToString();
        Choices(KeepChoices, [(KeepFor.UntilPowerOff, "電源を切るまで"), (KeepFor.EightHours, "8時間"), (KeepFor.FourHours, "4時間"), (KeepFor.TwoHours, "2時間")], (s, v) => s.Keep = v);
        Choices(CaptureChoices, [(CaptureApp.SnippingTool, "Snipping Tool"), (CaptureApp.Flameshot, "Flameshot"), (CaptureApp.Other, "その他")], (s, v) =>
        {
            s.CaptureWith = v;
            UpdateCaptureApp();
        });
        foreach (var (arguments, name) in new[] { (CaptureCommand.FlameshotButtons, "いつものボタンを出す"), (CaptureCommand.FlameshotCopy, "確定したらコピー") })
        {
            var b = new RadioButton { Content = name, Tag = arguments, GroupName = nameof(FlameshotChoices), Style = (Style)FindResource("Segment") };
            b.Checked += (_, _) => FlameshotArgumentsBox.Text = _loading ? FlameshotArgumentsBox.Text : arguments;
            FlameshotChoices.Children.Add(b);
        }

        FlameshotArgumentsBox.TextChanged += (_, _) => Change(s =>
        {
            s.FlameshotArguments = CaptureCommand.FlameshotArguments(FlameshotArgumentsBox.Text);
            UpdateCaptureApp();
        });
        FlameshotArgumentsBox.LostKeyboardFocus += (_, _) => FlameshotArgumentsBox.Text = _panel.Settings.FlameshotArguments;
        FlameshotButton.Click += (_, _) => Browse(path => _panel.Settings.FlameshotPath = path);
        OtherButton.Click += (_, _) => Browse(path => _panel.Settings.CapturePath = path);
        OtherPathBox.TextChanged += (_, _) => Change(s =>
        {
            s.CapturePath = OtherPathBox.Text;
            UpdateCaptureApp();
        });
        OtherArgumentsBox.TextChanged += (_, _) => Change(s =>
        {
            s.CaptureArguments = OtherArgumentsBox.Text;
            UpdateCaptureApp();
        });
        Choices(PlaceChoices, [(PanelPlace.Mouse, "マウスのそば"), (PanelPlace.Caret, "入力位置のそば")], (s, v) => s.Place = v);
        Choices(LookChoices, [(Look.Auto, "Windows に合わせる"), (Look.Light, "明るい"), (Look.Dark, "暗い")], (s, v) => s.Look = v);
        VersionText.Text = $"clip polish {Assembly.GetExecutingAssembly().GetName().Version}　このアプリは通信をしません。";
    }

    internal void Attach(PanelWindow panel) => _panel = panel;

    internal void Load(bool glassWorks)
    {
        _loading = true;
        var s = _panel.Settings;
        Check(KeepChoices, s.Keep);
        Check(PlaceChoices, s.Place);
        Check(LookChoices, s.Look);
        LockCheck.IsChecked = s.ClearOnLock;
        SleepCheck.IsChecked = s.ClearOnSleep;
        OpenKeyBox.Text = s.OpenKey;
        CaptureKeyBox.Text = s.CaptureKey;
        DelayedKeyBox.Text = s.DelayedCaptureKey;
        Check(CaptureChoices, s.CaptureWith);
        FlameshotArgumentsBox.Text = s.FlameshotArguments;
        OtherPathBox.Text = s.CapturePath;
        OtherArgumentsBox.Text = s.CaptureArguments;
        UpdateCaptureApp();
        DelayBox.Text = s.CaptureDelaySeconds.ToString();
        GlassSlider.Value = s.Glass;
        GlassSlider.IsEnabled = glassWorks;
        GlassNote.Text = glassWorks ? "" : "この Windows の設定か版では、すりガラスを使えません。";
        GlassNote.Visibility = glassWorks ? Visibility.Collapsed : Visibility.Visible;
        ExcludedBox.Text = string.Join("\n", s.ExcludedApps);
        AutostartCheck.IsChecked = Autostart.IsOn;
        _loading = false;
        Focus();
    }

    /// <summary>撮影に使うアプリを選ぶ所まで送る。</summary>
    internal void ShowCaptureApp() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        OtherPart.BringIntoView();
        CaptureHead.BringIntoView();
    });

    /// <returns>このキーを使ったら true。</returns>
    internal bool OnKey(Key key)
    {
        if (key != Key.Escape)
        {
            return false;
        }

        _panel.BackToPick();
        return true;
    }

    /// <summary>選んだアプリに要る欄だけを出し、見つかっているかを書く。</summary>
    private void UpdateCaptureApp()
    {
        var s = _panel.Settings;
        var found = s.CaptureWith == CaptureApp.SnippingTool ? null : Capture.Command(s);
        FlameshotPart.Visibility = s.CaptureWith == CaptureApp.Flameshot ? Visibility.Visible : Visibility.Collapsed;
        OtherPart.Visibility = s.CaptureWith == CaptureApp.Other ? Visibility.Visible : Visibility.Collapsed;
        var old = found is null ? null : Capture.TooOld(found);
        FlameshotNote.Text = found is null ? "flameshot.exe が見つかりません。場所を選んでください。"
            : old is null ? $"{found.Exe} を使います。" : $"{old}。\n{found.Exe}";
        FlameshotArgumentsNote.Text = s.FlameshotArguments switch
        {
            CaptureCommand.FlameshotButtons => "Ctrl+C かコピーのボタンで、履歴に載ります。Ctrl+S なら、ファイルに保存できます。",
            CaptureCommand.FlameshotCopy => "Enter かチェックのボタンで、履歴に載ります。コピー、保存、ピン留めのボタンは出ません。",
            _ => "書いたとおりの引数で呼びます。クリップボードに入った画像は、履歴に載ります。",
        };

        // 書いている途中の欄を書き換えないよう、選んだ印だけを引数に合わせる
        var loading = _loading;
        _loading = true;
        foreach (var b in FlameshotChoices.Children.OfType<RadioButton>())
        {
            b.IsChecked = s.FlameshotArguments.Equals(b.Tag);
        }

        _loading = loading;
        OtherNote.Text = s.CapturePath.Trim().Length == 0 ? "使う exe を選んでください。"
            : found is null ? "この場所に exe がありません。"
            : old is null ? "" : $"{old}。";
        OtherNote.Visibility = OtherNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Browse(Action<string> set)
    {
        var dialog = new OpenFileDialog { Title = "撮影に使うアプリを選ぶ", Filter = "アプリ (*.exe)|*.exe" };
        if (dialog.ShowDialog(_panel) == true)
        {
            Change(_ => set(dialog.FileName));
            OtherPathBox.Text = _panel.Settings.CapturePath;
            UpdateCaptureApp();
        }
    }

    private static void Check<T>(Panel panel, T value)
        where T : struct, Enum
    {
        foreach (var b in panel.Children.OfType<RadioButton>())
        {
            b.IsChecked = value.Equals(b.Tag);
        }
    }

    private void Choices<T>(Panel panel, (T Value, string Name)[] choices, Action<Settings, T> set)
        where T : struct, Enum
    {
        foreach (var (value, name) in choices)
        {
            var b = new RadioButton { Content = name, Tag = value, GroupName = typeof(T).Name, Style = (Style)FindResource("Segment") };
            b.Checked += (_, _) => Change(s => set(s, value));
            panel.Children.Add(b);
        }
    }

    private void Setup(HotkeyBox box, Func<Settings, string> get, Action<Settings, string> set)
    {
        // 今のホットキーを押しても欄に届くよう、選んでいる間は登録を外す
        box.GotKeyboardFocus += (_, _) => _panel.Shell.SuspendHotkeys();
        box.LostKeyboardFocus += (_, _) => _panel.Shell.RegisterHotkeys();
        box.Picked += text =>
        {
            var before = get(_panel.Settings);
            set(_panel.Settings, text);
            if (_panel.Shell.RegisterHotkeys().Contains(text))
            {
                set(_panel.Settings, before);
                _panel.Toast($"{text} は使えません。ほかのアプリか、別の機能が使っています");
            }
            else
            {
                _panel.Shell.SaveSettings();
                _panel.Toast($"{text} に変えました");
            }

            box.Text = get(_panel.Settings);
            _panel.Shell.SuspendHotkeys();
        };
    }

    private void Change(Action<Settings> change)
    {
        if (_loading || _panel is null)
        {
            return;
        }

        change(_panel.Settings);
        _panel.Shell.SaveSettings();
        _panel.ApplyLook();
    }

    private void ChangeAutostart()
    {
        try
        {
            Autostart.Set(AutostartCheck.IsChecked == true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            _panel.Toast("自動起動の設定を変えられませんでした");
        }

        AutostartCheck.IsChecked = Autostart.IsOn;
    }
}
