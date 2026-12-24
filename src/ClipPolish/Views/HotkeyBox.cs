using System.Windows.Controls;
using System.Windows.Input;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>押したキーの組み合わせをそのまま受け取る欄。</summary>
public sealed class HotkeyBox : TextBox
{
    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        ToolTip = "この欄を選んで、使いたいキーを押します";
    }

    public event Action<string>? Picked;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            var k => k,
        };
        var mods = Keyboard.Modifiers;
        if (key is Key.Tab or Key.Escape && mods is ModifierKeys.None or ModifierKeys.Shift)
        {
            return;
        }

        e.Handled = true;
        Pick(key, mods);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);

        // PrtSc だけは、押したときではなく離したときにしか届かない
        if (e.Key == Key.Snapshot || e.SystemKey == Key.Snapshot)
        {
            e.Handled = true;
            Pick(Key.Snapshot, Keyboard.Modifiers);
        }
    }

    private void Pick(Key key, ModifierKeys mods)
    {
        // WPF の修飾キーの値は、RegisterHotKey のものと同じ並び
        var hotkey = new Hotkey((HotkeyModifiers)(int)mods, KeyInterop.VirtualKeyFromKey(key));
        if (hotkey.IsUsable)
        {
            Picked?.Invoke(hotkey.ToString());
        }
    }
}
