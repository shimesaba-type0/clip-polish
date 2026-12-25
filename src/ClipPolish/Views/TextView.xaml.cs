using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>貼る前に文字を直す画面。</summary>
public partial class TextView : UserControl
{
    private readonly Dictionary<Guid, string> _drafts = [];
    private PanelWindow _panel = null!;
    private ClipItem? _item;

    public TextView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => _panel.BackToPick();
        PasteButton.Click += (_, _) => Paste();
        Editor.TextChanged += (_, _) =>
        {
            if (_item is not null)
            {
                if (Editor.Text == _item.Text)
                {
                    _drafts.Remove(_item.Id);
                }
                else
                {
                    _drafts[_item.Id] = Editor.Text;
                }

                ShowCount(_item);
            }
        };
    }

    internal void Attach(PanelWindow panel) => _panel = panel;

    internal void Load(ClipItem item)
    {
        SetText(_drafts.GetValueOrDefault(item.Id, item.Text));
        Editor.CaretIndex = Editor.Text.Length;
        TitleText.Text = $"{KindNames.Of(item.Kind)}を磨く";
        _item = item;
        ShowCount(item);
        Editor.Focus();
    }

    /// <summary>画面を離れる。直しかけの文字は控えにだけ残す。</summary>
    internal void Release() => SetText("");

    internal void KeepDrafts(Func<Guid, bool> alive)
    {
        foreach (var id in _drafts.Keys.Where(id => !alive(id)).ToList())
        {
            _drafts.Remove(id);
        }
    }

    /// <returns>このキーを使ったら true。</returns>
    internal bool OnKey(Key key, ModifierKeys mods)
    {
        if (key == Key.Enter && mods == ModifierKeys.Control)
        {
            Paste();
            return true;
        }

        if (key == Key.Escape)
        {
            _panel.BackToPick();
            return true;
        }

        return false;
    }

    internal void FocusEditor() => Editor.Focus();

    /// <summary>前に開いた項目の文字まで「元に戻す」で出てこないよう、履歴ごと入れ替える。</summary>
    private void SetText(string text)
    {
        _item = null;
        Editor.IsUndoEnabled = false;
        Editor.Text = text;
        Editor.IsUndoEnabled = true;
    }

    private void Paste()
    {
        if (_item is not null && Editor.Text.Length > 0)
        {
            _panel.PasteText(_item, Editor.Text);
        }
    }

    private void ShowCount(ClipItem item)
    {
        var before = Count(item.Text);
        var after = Count(Editor.Text);
        CountText.Text = before == after ? $"{after}文字" : $"{before}文字 → {after}文字";

        // 絵文字なども1文字と数える。長い文では打つたびに重くなるので、おおまかに数える
        static int Count(string text) => text.Length > 50_000 ? text.Length : new StringInfo(text).LengthInTextElements;
    }
}
