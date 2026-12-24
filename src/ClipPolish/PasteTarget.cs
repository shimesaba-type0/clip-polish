using System.Diagnostics;
using System.Windows;
using ClipPolish.Core;
using ClipPolish.Win32;

namespace ClipPolish;

internal enum PasteResult
{
    Pasted,

    /// <summary>貼り先が管理者権限で動いているので、クリップボードに置くだけにした。</summary>
    Elevated,

    /// <summary>貼り先がわからないか前に出せなかったので、クリップボードに置くだけにした。</summary>
    NoTarget,

    /// <summary>クリップボードをほかのアプリが使っていて、置けなかった。</summary>
    ClipboardBusy,
}

/// <summary>
/// パネルが選んだものを渡す先。いまは「元のアプリ」だけだが、パネルはこの形しか知らない。
/// 編集中にもう1枚呼んだパネルには、呼び出し元の編集欄をこの形で渡す。
/// </summary>
internal interface IPasteTarget
{
    /// <summary>渡す相手がまだあるか。</summary>
    bool Exists { get; }

    /// <summary>文字の入力位置。わからなければ null。</summary>
    RectI? Caret { get; }

    /// <summary>パネルを隠す前に呼ぶ。前に出る権利は、いま前にいるアプリだけが渡せる。</summary>
    void TakeFocus();

    /// <param name="leave">パネルを隠す。準備ができて、貼り先に移るときに呼ぶ。</param>
    Task<PasteResult> PasteAsync(ClipItem item, bool plain, Action leave);
}

/// <summary>パネルを開いたときに前にあったアプリ。</summary>
internal sealed class ForegroundApp : IPasteTarget
{
    private static readonly string[] Shell = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "Progman", "WorkerW"];

    private readonly IntPtr _window;
    private readonly ClipboardWriter _writer;

    private ForegroundApp(IntPtr window, ClipboardWriter writer)
    {
        _window = window;
        _writer = writer;
        Caret = window == IntPtr.Zero ? null : Native.CaretOf(window);
    }

    public static ForegroundApp Current(ClipboardWriter writer)
    {
        var w = Native.GetForegroundWindow();
        var ours = Native.PidOf(w) == Environment.ProcessId;
        return new ForegroundApp(ours || Shell.Contains(Native.ClassOf(w)) ? IntPtr.Zero : w, writer);
    }

    public bool Exists => _window != IntPtr.Zero && Native.IsWindow(_window);

    public RectI? Caret { get; }

    public void TakeFocus()
    {
        if (Exists)
        {
            Native.SetForegroundWindow(_window);
        }
    }

    public async Task<PasteResult> PasteAsync(ClipItem item, bool plain, Action leave)
    {
        if (!await _writer.WriteAsync(item, plain))
        {
            return PasteResult.ClipboardBusy;
        }

        // Enter などを押したまま移ると、その続きが貼り先に届いてしまう。チャットなら書きかけを送りかねない
        await Until(() => !new[] { 0x0D, 0x09, 0x10, 0x11, 0x12 }.Any(Native.IsDown), 1500);
        TakeFocus();
        leave();
        if (!Exists)
        {
            return PasteResult.NoTarget;
        }

        if (!Environment.IsPrivilegedProcess && Native.IsElevated(Native.PidOf(_window)))
        {
            return PasteResult.Elevated;
        }

        if (!await Until(() => Native.GetForegroundWindow() == _window, 700))
        {
            // 中でさらに小さな窓を開いているアプリもあるので、同じアプリなら貼ってよい
            if (Native.PidOf(Native.GetForegroundWindow()) != Native.PidOf(_window))
            {
                return PasteResult.NoTarget;
            }
        }

        // 前に出てから、文字を受け取れるようになるまでの間
        await Task.Delay(40);
        return Native.SendPaste() ? PasteResult.Pasted : PasteResult.NoTarget;
    }

    private static async Task<bool> Until(Func<bool> done, int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.ElapsedMilliseconds > milliseconds)
            {
                return false;
            }

            await Task.Delay(10);
        }

        return true;
    }
}

/// <summary>履歴の1件をクリップボードに置く。</summary>
internal sealed class ClipboardWriter(MessageWindow owner)
{
    public async Task<bool> WriteAsync(ClipItem item, bool plain)
    {
        var dib = item.Kind == ClipKind.Image ? await Task.Run(() => Images.ToDib(item.Png!)) : null;
        for (var i = 0; i < 12; i++)
        {
            if (ClipboardAccess.TryWrite(owner.Handle, item, plain, dib))
            {
                return true;
            }

            await Task.Delay(40);
        }

        return false;
    }
}
