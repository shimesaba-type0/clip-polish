using System.IO;
using System.Reflection;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClipPolish.Core;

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
        Choices(KeepChoices, [(KeepFor.UntilPowerOff, "電源を切るまで"), (KeepFor.EightHours, "8時間"), (KeepFor.FourHours, "4時間"), (KeepFor.TwoHours, "2時間")], (s, v) => s.Keep = v);
        Choices(PlaceChoices, [(PanelPlace.Mouse, "マウスのそば"), (PanelPlace.Caret, "入力位置のそば")], (s, v) => s.Place = v);
        Choices(LookChoices, [(Look.Auto, "Windows に合わせる"), (Look.Light, "明るい"), (Look.Dark, "暗い")], (s, v) => s.Look = v);
        VersionText.Text = $"clip polish {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}　このアプリは通信をしません。";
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
        DelayedLabel.Text = $"{s.CaptureDelaySeconds}秒待って撮る";
        GlassSlider.Value = s.Glass;
        GlassSlider.IsEnabled = glassWorks;
        GlassNote.Text = glassWorks ? "" : "この Windows の設定か版では、すりガラスを使えません。";
        GlassNote.Visibility = glassWorks ? Visibility.Collapsed : Visibility.Visible;
        ExcludedBox.Text = string.Join("\n", s.ExcludedApps);
        AutostartCheck.IsChecked = Autostart.IsOn;
        _loading = false;
        Focus();
    }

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
