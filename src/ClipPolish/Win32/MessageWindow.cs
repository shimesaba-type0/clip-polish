using System.Windows.Interop;
using ClipPolish.Core;

namespace ClipPolish.Win32;

/// <summary>画面に出ない窓。クリップボードの変化とホットキーを受け取り、クリップボードの持ち主にもなる。</summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _hotkeys = [];

    public MessageWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("clip polish messages")
        {
            ParentWindow = Native.HWND_MESSAGE,
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        });
        _source.AddHook(Hook);
        Listening = Native.AddClipboardFormatListener(Handle);
    }

    public IntPtr Handle => _source.Handle;

    /// <summary>クリップボードの変化を受け取れる状態か。</summary>
    public bool Listening { get; }

    public event Action? ClipboardChanged;

    /// <returns>ほかのアプリが同じキーを使っていれば false。</returns>
    public bool Register(int id, Hotkey key, Action action)
    {
        Unregister(id);
        if (!Native.RegisterHotKey(Handle, id, (uint)key.Modifiers | Native.MOD_NOREPEAT, (uint)key.VirtualKey))
        {
            return false;
        }

        _hotkeys[id] = action;
        return true;
    }

    public void Unregister(int id)
    {
        if (_hotkeys.Remove(id))
        {
            Native.UnregisterHotKey(Handle, id);
        }
    }

    public void Dispose()
    {
        foreach (var id in _hotkeys.Keys.ToList())
        {
            Unregister(id);
        }

        Native.RemoveClipboardFormatListener(Handle);
        _source.Dispose();
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_CLIPBOARDUPDATE)
        {
            ClipboardChanged?.Invoke();
            handled = true;
        }
        else if (msg == Native.WM_HOTKEY && _hotkeys.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }

        return IntPtr.Zero;
    }
}
