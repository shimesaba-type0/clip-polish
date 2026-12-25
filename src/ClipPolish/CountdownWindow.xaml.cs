using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ClipPolish.Win32;

namespace ClipPolish;

/// <summary>
/// 撮るまでの残り秒数。フォーカスを取らないので、ほかのアプリで開いたメニューは開いたまま残る。
/// 撮り始める前に消える。
/// </summary>
public partial class CountdownWindow : Window
{
    private const int WidthInDip = 210;
    private const int HeightInDip = 90;

    private readonly int _seconds;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch _clock = new();
    private readonly TaskCompletionSource<bool> _done = new();
    private bool _ended;

    internal CountdownWindow(int seconds)
    {
        _seconds = seconds;
        InitializeComponent();
        Width = WidthInDip;
        Height = HeightInDip;
        var handle = new WindowInteropHelper(this).EnsureHandle();

        // 押しても前に出ず、Alt+Tab の一覧にも出ない (WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW)
        Native.SetWindowLongPtr(handle, -20, Native.GetWindowLongPtr(handle, -20) | 0x08000080);
        HwndSource.FromHwnd(handle)!.AddHook(OnMessage);
        Place(handle);
        _tick.Tick += (_, _) => Count();
        MouseLeftButtonDown += (_, _) => Cancel();
        Closed += (_, _) => End(false);
    }

    /// <returns>最後まで待てたら true。途中でやめたら false。</returns>
    internal Task<bool> RunAsync()
    {
        _clock.Start();
        Count();
        Show();
        _tick.Start();
        return _done.Task;
    }

    /// <summary>Esc でもやめられることを書く。</summary>
    internal void OfferEscape() => HowToStop.Text = "Esc かクリックでやめる";

    internal void Cancel() => End(false);

    private void Count()
    {
        var left = (int)Math.Ceiling(_seconds - _clock.Elapsed.TotalSeconds);
        if (left <= 0)
        {
            End(true);
        }
        else if (Digits.Text != left.ToString())
        {
            Digits.Text = left.ToString();
            Title = $"撮影まで{left}秒";
        }
    }

    private void End(bool finished)
    {
        if (_ended)
        {
            return;
        }

        // 消してから知らせる。知らせた先で、すぐ撮り始めるため
        _ended = true;
        _tick.Stop();
        Close();
        _done.SetResult(finished);
    }

    /// <summary>ポインタのある画面の下の真ん中。ポインタのそばだと、撮りたいメニューに重なる。</summary>
    private static void Place(IntPtr handle)
    {
        Native.GetCursorPos(out var p);
        var (area, scale) = Native.ScreenAt(p.X, p.Y);
        int w = (int)Math.Round(WidthInDip * scale), h = (int)Math.Round(HeightInDip * scale);

        // 拡大率の違う画面へ移ると WPF が大きさを直すので、直った後にもう一度合わせる
        for (var i = 0; i < 2; i++)
        {
            Native.SetWindowPos(handle, IntPtr.Zero, area.X + (area.Width - w) / 2, area.Y + area.Height - h - (int)(24 * scale), w, h, 0x0014);
        }
    }

    private static IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_MOUSEACTIVATE)
        {
            handled = true;
            return 3; // MA_NOACTIVATE
        }

        return IntPtr.Zero;
    }
}
