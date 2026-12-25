namespace ClipPolish.Win32;

/// <summary>
/// 前に出たアプリの窓を、新しい順に覚える。開いたままのパネルは、ここを見て貼り先を決める。
/// clip polish 自身の窓、タスクバー、スタートメニュー、切り替え画面は数えない。デスクトップはファイルを貼れるので数える。
/// </summary>
internal sealed class RecentApps : IDisposable
{
    private const int Max = 20;

    /// <summary>スタートメニューや検索の窓。パネルを出すと閉じるので、貼り先にできない。</summary>
    private const string SearchClass = "Windows.UI.Core.CoreWindow";

    private static readonly string[] NotApps =
    [
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        SearchClass, "XamlExplorerHostIslandWindow", "MultitaskingViewFrame",
        "ForegroundStaging", "TaskSwitcherWnd",
    ];

    private readonly List<IntPtr> _windows = [];

    /// <summary>Windows から呼ばれるので、片付けられないように持っておく。</summary>
    private readonly Native.WinEventProc _callback;

    private readonly IntPtr _hook;

    public RecentApps()
    {
        _callback = (_, _, hwnd, _, _, _, _) => Note(hwnd);

        // EVENT_SYSTEM_FOREGROUND だけを、自分のプロセスを除いて受け取る
        _hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, _callback, 0, 0, 2);
        Note(Native.GetForegroundWindow());
    }

    /// <summary>パネルを新しく開くときの貼り先。検索を開いていたら、関係のない前のアプリには貼らない。</summary>
    public IntPtr Front => Native.ClassOf(Native.GetForegroundWindow()) == SearchClass ? IntPtr.Zero : Latest;

    /// <summary>いちばん最近使った、まだ画面にある窓。なければ 0。</summary>
    public IntPtr Latest
    {
        get
        {
            Note(Native.GetForegroundWindow());
            _windows.RemoveAll(w => !Native.IsWindow(w));
            return _windows.Find(w => Native.IsWindowVisible(w) && !Native.IsIconic(w));
        }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_hook);
        }
    }

    private void Note(IntPtr window)
    {
        if (window == IntPtr.Zero || Native.PidOf(window) == Environment.ProcessId || NotApps.Contains(Native.ClassOf(window)))
        {
            return;
        }

        _windows.Remove(window);
        _windows.Insert(0, window);
        if (_windows.Count > Max)
        {
            _windows.RemoveAt(Max);
        }
    }
}
