using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>定型文の変数を、貼る直前に埋める画面。</summary>
public partial class FillView : UserControl
{
    /// <summary>見本に出す長さ。長い文を打つたびに並べ直すと重くなる。</summary>
    private const int PreviewLength = 20_000;

    /// <summary>前に入れた値。メモリの中だけに持つ。</summary>
    private readonly Dictionary<Guid, Dictionary<string, string>> _last = [];

    private readonly List<(string Name, TextBox Box)> _boxes = [];
    private PanelWindow _panel = null!;
    private ClipItem? _item;
    private string _text = "";

    /// <summary>最後に打っていた欄。</summary>
    private TextBox? _current;

    public FillView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => _panel.BackFromFill();
        PasteButton.Click += (_, _) => Paste();
        RawButton.Click += (_, _) =>
        {
            if (_item is not null)
            {
                _panel.PasteUnfilled(_item, _text);
            }
        };
    }

    internal void Attach(PanelWindow panel) => _panel = panel;

    /// <param name="text">磨いている途中なら、item の中身とは違うことがある。</param>
    internal void Load(ClipItem item, string text)
    {
        Release();
        (_item, _text) = (item, text);
        TitleText.Text = item.Label;
        var last = _last.GetValueOrDefault(item.Id);
        foreach (var (name, value) in Snippet.Fields(text))
        {
            Slots.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = name, Margin = new Thickness(0, 0, 10, 8), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var box = new TextBox
            {
                Text = last?.GetValueOrDefault(name) ?? value,
                Margin = new Thickness(0, 0, 0, 8),
                Style = (Style)FindResource("Input"),
            };
            AutomationProperties.SetName(box, name);
            box.TextChanged += (_, _) => ShowPreview();
            box.GotKeyboardFocus += (_, _) => _current = box;
            Grid.SetRow(label, _boxes.Count);
            Grid.SetRow(box, _boxes.Count);
            Grid.SetColumn(box, 1);
            Slots.Children.Add(label);
            Slots.Children.Add(box);
            _boxes.Add((name, box));
        }

        ShowPreview();
        FocusFirst();
    }

    /// <summary>画面を離れる。</summary>
    internal void Release()
    {
        (_item, _text, _current) = (null, "", null);
        _boxes.Clear();
        Slots.Children.Clear();
        Slots.RowDefinitions.Clear();
        Preview.Inlines.Clear();
    }

    internal void KeepDrafts(Func<Guid, bool> alive)
    {
        foreach (var id in _last.Keys.Where(id => !alive(id)).ToList())
        {
            _last.Remove(id);
        }
    }

    /// <summary>定型文が書き換わったので、前に入れた値を忘れる。初めの値が変わっていることがある。</summary>
    internal void Forget(Guid id) => _last.Remove(id);

    /// <summary>ほかの窓から戻ってきた。打ちかけの文字を選び直さずに、続きから打てるようにする。</summary>
    internal void FocusAgain() => _current?.Focus();

    /// <summary>空の欄があればそこへ、なければ最初の欄へ。</summary>
    private void FocusFirst()
    {
        if (_boxes.Count > 0)
        {
            var box = _boxes.Select(b => b.Box).FirstOrDefault(b => b.Text.Length == 0) ?? _boxes[0].Box;
            box.Focus();
            box.SelectAll();
        }
    }

    /// <returns>このキーを使ったら true。</returns>
    internal bool OnKey(Key key, ModifierKeys mods)
    {
        if (key == Key.Escape)
        {
            _panel.BackFromFill();
            return true;
        }

        if (key == Key.Enter && mods == ModifierKeys.Control)
        {
            Paste();
            return true;
        }

        var at = _boxes.FindIndex(b => b.Box.IsKeyboardFocused);
        if (key != Key.Enter || mods != ModifierKeys.None || at < 0)
        {
            return false;
        }

        // 次の空いている欄へ。全部埋まっていれば貼る。空のまま貼るのは Ctrl+Enter だけ
        var boxes = _boxes.Select(b => b.Box).ToList();
        if (boxes.Skip(at + 1).Concat(boxes.Take(at)).FirstOrDefault(b => b.Text.Length == 0) is { } empty)
        {
            empty.Focus();
        }
        else if (boxes[at].Text.Length > 0)
        {
            Paste();
        }

        return true;
    }

    private Dictionary<string, string> Values() => _boxes.ToDictionary(b => b.Name, b => b.Box.Text);

    private void Paste()
    {
        if (_item is not { } item)
        {
            return;
        }

        var values = Values();
        _last[item.Id] = values;
        _panel.PasteFilled(Snippet.Fill(_text, values, DateTime.Now));
    }

    private void ShowPreview()
    {
        var values = Values();
        Hint.Text = values.Values.Any(v => v.Length == 0) ? "Enter で次の空いた欄へ" : "Enter で貼る";
        Preview.Inlines.Clear();
        var left = PreviewLength;
        foreach (var piece in Snippet.Pieces(_text, DateTime.Now))
        {
            var value = piece is { Name: { } name, Auto: false } ? values.GetValueOrDefault(name, "") : piece.Text;
            var empty = value.Length == 0;
            var shown = empty ? $" {piece.Name} " : value.Length > left ? value[..left] + "…" : value;
            var run = new Run(shown);
            if (piece is { Name: not null, Auto: false })
            {
                run.SetResourceReference(TextElement.BackgroundProperty, empty ? "Line" : "Mark");
                if (empty)
                {
                    run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                }
            }

            Preview.Inlines.Add(run);
            left -= value.Length;
            if (left <= 0)
            {
                break;
            }
        }
    }
}
