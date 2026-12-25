using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>
/// 貼る前に文字を直す画面。「元に戻す」は、打った文字もまとめて直した分も、入力欄の1つの履歴で受け持つ。
/// </summary>
public partial class TextView : UserControl
{
    private static readonly (string Name, string Prefix, string Suffix)[] SampleMarks =
    [
        ("・", "・", ""),
        ("- ", "- ", ""),
        ("番号", "%n. ", ""),
        ("001", "%3n ", ""),
        ("> ", "> ", ""),
        ("\"…\",", "\"", "\","),
    ];

    private readonly Dictionary<Guid, string> _drafts = [];
    private PanelWindow _panel = null!;
    private ClipItem? _item;

    /// <summary>行頭・行末の欄に打っている間だけある。打つたびに、元の文から作り直す。</summary>
    private LineWork? _lines;

    /// <summary>自分で書き換えている途中。人が打ったのと区別する。</summary>
    private bool _busy;

    public TextView()
    {
        InitializeComponent();
        foreach (var (name, prefix, suffix) in SampleMarks)
        {
            var b = new Button { Content = name, Focusable = false, Style = (Style)FindResource("SmallButton") };
            System.Windows.Automation.AutomationProperties.SetName(b, $"ひな形 {name.Trim()}");
            b.Click += (_, _) => Settled(() => UseSample(prefix, suffix));
            Samples.Children.Add(b);
        }

        BackButton.Click += (_, _) => _panel.BackToPick();
        PasteButton.Click += (_, _) => Paste();
        UndoButton.Click += (_, _) => Editor.Undo();
        RedoButton.Click += (_, _) => Editor.Redo();
        JoinButton.Click += (_, _) => Settled(JoinLines);
        VariableButton.Click += (_, _) => Settled(MakeVariable);
        KeepButton.Click += (_, _) => Settled(Keep);
        DownButton.Checked += (_, _) => CountDown(true);
        DownButton.Unchecked += (_, _) => CountDown(false);
        Editor.TextChanged += (_, _) =>
        {
            if (_item is null || _busy)
            {
                return;
            }

            EndLines();
            ShowState();
        };
        foreach (var box in new[] { PrefixBox, SuffixBox, FromBox, StepBox })
        {
            box.TextChanged += (_, _) => RunLines();
        }

        PrefixBox.GotKeyboardFocus += (_, _) => StartOverIfSelected();
        SuffixBox.GotKeyboardFocus += (_, _) => StartOverIfSelected();
    }

    /// <summary>行頭・行末に足している途中の状態。</summary>
    private sealed class LineWork(string source, int first, int last, bool whole)
    {
        /// <summary>足し始める前の文。</summary>
        public string Source => source;
        public int First => first;
        public int Last => last;

        /// <summary>行を選ばずに、文の全部に足している。</summary>
        public bool Whole => whole;
        public int Count { get; set; }

        /// <summary>入力欄の「元に戻す」の先頭に、こちらで足した1手がある。</summary>
        public bool Applied { get; set; }
    }

    internal void Attach(PanelWindow panel) => _panel = panel;

    internal void Load(ClipItem item)
    {
        SetText(_drafts.GetValueOrDefault(item.Id, item.Text));
        Editor.CaretIndex = Editor.Text.Length;
        TitleText.Text = $"{KindNames.Of(item.Kind)}を磨く";
        _item = item;
        ShowState();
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
    internal bool OnKey(Key key, ModifierKeys mods, bool repeat)
    {
        Action? act = (key, mods) switch
        {
            (Key.Enter, ModifierKeys.Control) => Paste,
            (Key.Escape, _) => _panel.BackToPick,
            (Key.H, ModifierKeys.Alt) => () => FocusBox(PrefixBox),
            (Key.E, ModifierKeys.Alt) => () => FocusBox(SuffixBox),
            (Key.J, ModifierKeys.Alt) => JoinLines,
            (Key.V, ModifierKeys.Alt) => MakeVariable,
            (Key.S, ModifierKeys.Control) => Keep,

            // 文の欄は自分で戻せる。行頭などの欄にいるときも、文のほうを戻す
            (Key.Z or Key.Y, ModifierKeys.Control) when Editor.IsKeyboardFocused => null,
            (Key.Z, ModifierKeys.Control) => () => Editor.Undo(),
            (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift) => () => Editor.Redo(),
            (Key.Up or Key.Down, ModifierKeys.None) when FromBox.IsKeyboardFocused || StepBox.IsKeyboardFocused => () =>
            {
                var box = FromBox.IsKeyboardFocused ? FromBox : StepBox;
                box.Text = (NumberIn(box) + (key == Key.Up ? 1 : -1)).ToString(CultureInfo.InvariantCulture);
                box.SelectAll();
            },
            _ => null,
        };
        if (act is null)
        {
            return false;
        }

        // 押しっぱなしで何度も保存したり、変数がいくつも入ったりしないようにする
        if (!repeat || key is Key.Z or Key.Y or Key.Up or Key.Down)
        {
            act();
        }

        return true;
    }

    internal void FocusEditor() => Editor.Focus();

    /// <summary>磨いている間に元の項目が履歴から消えていたら、直した文字を新しい1件として残す。</summary>
    /// <returns>残したものがあれば true。</returns>
    internal bool Rescue()
    {
        if (_item is not { } item || Editor.Text == item.Text || string.IsNullOrWhiteSpace(Editor.Text) || _panel.History.Items.Any(i => i.Id == item.Id))
        {
            return false;
        }

        _panel.History.Add(ClipItem.FromText(Editor.Text, "clip polish", DateTimeOffset.Now));
        return true;
    }

    /// <summary>磨いているものが差し替わった。書きかけの文字はそのままにする。</summary>
    internal void Follow(ClipItem item)
    {
        if (_item?.Id == item.Id)
        {
            _item = item;
            ShowState();
        }
    }

    /// <summary>前に開いた項目の文字まで「元に戻す」で出てこないよう、履歴ごと入れ替える。</summary>
    private void SetText(string text)
    {
        _item = null;
        EndLines();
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

    /// <summary>ボタンはフォーカスを取らないので、日本語の変換の途中なら、先に確定させてから動かす。</summary>
    private void Settled(Action act)
    {
        if (Keyboard.FocusedElement is TextBox box)
        {
            BackButton.Focus();
            box.Focus();
        }

        act();
    }

    // ---- 行頭・行末 ----
    private static void FocusBox(TextBox box)
    {
        box.Focus();
        box.SelectAll();
    }

    /// <summary>足した後に別の行を選んでいたら、そこから新しく足し始める。</summary>
    private void StartOverIfSelected()
    {
        if (_lines is not null && Editor.SelectionLength > 0)
        {
            EndLines();
        }
    }

    /// <summary>同じひな形をもう一度押すと外れる。</summary>
    private void UseSample(string prefix, string suffix)
    {
        StartOverIfSelected();
        var same = PrefixBox.Text == prefix && SuffixBox.Text == suffix;
        SetMarks(same ? "" : prefix, same ? "" : suffix, FromBox.Text, StepBox.Text);
        RunLines();
    }

    /// <summary>最後の行が1になるように数えて下がる。もう一度押すと、1から数えて上がる。</summary>
    private void CountDown(bool on)
    {
        if (!_busy && _lines is { } work)
        {
            SetMarks(PrefixBox.Text, SuffixBox.Text, on ? work.Count.ToString(CultureInfo.InvariantCulture) : "1", on ? "-1" : "1");
            RunLines();
        }
    }

    private void RunLines()
    {
        if (_item is null || _busy)
        {
            return;
        }

        var (prefix, suffix) = (PrefixBox.Text, SuffixBox.Text);
        var empty = prefix.Length == 0 && suffix.Length == 0;
        if (_lines is null)
        {
            if (empty)
            {
                return;
            }

            var whole = Editor.SelectionLength == 0;
            var (first, last) = whole ? (0, int.MaxValue) : TextLines.Range(Editor.Text, Editor.SelectionStart, Editor.SelectionLength);
            _lines = new LineWork(Editor.Text, first, last, whole);
        }

        var work = _lines;
        (var text, work.Count) = LineMarks.Apply(work.Source, prefix, suffix, NumberIn(FromBox), NumberIn(StepBox), work.First, work.Last);
        var top = Editor.VerticalOffset;
        Quietly(() =>
        {
            // 1文字打つごとに積まず、足した分は全部で1手にする
            if (work.Applied)
            {
                Editor.Undo();
                work.Applied = false;
            }

            if (Editor.Text != text)
            {
                Editor.Text = text;
                Editor.CaretIndex = text.Length;
                work.Applied = true;
            }
        });
        Editor.ScrollToVerticalOffset(top);
        if (empty)
        {
            _lines = null;
        }

        ShowState();
    }

    /// <summary>足した分をそのまま文の一部にして、欄を空に戻す。</summary>
    private void EndLines()
    {
        _lines = null;
        SetMarks("", "", "1", "1");
        ShowLines();
    }

    private void SetMarks(string prefix, string suffix, string from, string step) => Quietly(() =>
    {
        PrefixBox.Text = prefix;
        SuffixBox.Text = suffix;
        FromBox.Text = from;
        StepBox.Text = step;
    });

    private void Quietly(Action change)
    {
        var before = _busy;
        _busy = true;
        try
        {
            change();
        }
        finally
        {
            _busy = before;
        }
    }

    private static long NumberIn(TextBox box) => long.TryParse(box.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // ---- 改行・定型文 ----
    private void JoinLines()
    {
        if (_item is null)
        {
            return;
        }

        // 選んでいるときは、行の途中からでも、かかっている行を全部つなぐ
        var selected = Editor.SelectionLength > 0;
        var (start, length) = selected ? TextLines.Whole(Editor.Text, Editor.SelectionStart, Editor.SelectionLength) : (0, Editor.Text.Length);
        var (text, count) = LineJoin.Run(Editor.Text.Substring(start, length), all: selected);
        if (count == 0)
        {
            _panel.Toast(selected ? "選んだ所に、つなぐ改行がありません" : "文の途中の改行は見つかりません。行を選んで押すと、その行をつなぎます");
            return;
        }

        if (selected)
        {
            Editor.Select(start, length);
            Editor.SelectedText = text;
        }
        else
        {
            var top = Editor.VerticalOffset;
            Editor.Text = text;
            Editor.CaretIndex = text.Length;
            Editor.ScrollToVerticalOffset(top);
        }

        _panel.Toast($"改行を{count}か所つなぎました");
    }

    /// <summary>選んだ文字を初めの値にした変数を作り、続けて名前を打てるように、名前を選んでおく。</summary>
    private void MakeVariable()
    {
        if (_item is null)
        {
            return;
        }

        var (at, chosen) = (Editor.SelectionStart, Editor.SelectedText);
        if (Snippet.NameAt(Editor.Text, at, chosen.Length) is { } known)
        {
            Editor.Focus();
            Editor.Select(known.Start, known.Length);
            _panel.Toast("ここはもう変数です。名前を打ち直せます");
            return;
        }

        if (!Snippet.CanBeDefault(chosen))
        {
            _panel.Toast("変数にできるのは、1行の中の300文字までで、{ } を含まない所です");
            return;
        }

        var name = Snippet.NewName(Editor.Text);
        Editor.SelectedText = "{{" + name + (chosen.Length > 0 ? ":" + chosen : "") + "}}";
        Editor.Focus();
        Editor.Select(at + 2, name.Length);
        _panel.Toast("続けて名前を打てます");
    }

    private void Keep()
    {
        if (_item is { } item && KeepButton.IsEnabled)
        {
            _panel.KeepSnippet(item, Editor.Text);
        }
    }

    // ---- 表示 ----
    private void ShowState()
    {
        if (_item is not { } item)
        {
            return;
        }

        var text = Editor.Text;
        var changed = text != item.Text;
        if (changed)
        {
            _drafts[item.Id] = text;
        }
        else
        {
            _drafts.Remove(item.Id);
        }

        var before = Count(item.Text);
        var after = Count(text);
        CountText.Text = before == after ? $"{after}文字" : $"{before}文字 → {after}文字";
        KeepText.Text = item.Pinned ? "上書き保存" : "定型文に保存";
        System.Windows.Automation.AutomationProperties.SetName(KeepButton, KeepText.Text);
        KeepButton.ToolTip = item.Pinned ? "このピンを、いまの文字で上書きします (Ctrl+S)" : "ピン留めの中に残し、いつでも貼れるようにします (Ctrl+S)";
        KeepButton.IsEnabled = !string.IsNullOrWhiteSpace(text) && (changed || !item.Pinned);
        ShowLines();

        // 入力欄が「元に戻す」に積み終わるのは、文字が変わった知らせの後になる
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            UndoButton.IsEnabled = Editor.CanUndo;
            RedoButton.IsEnabled = Editor.CanRedo;
        });

        // 絵文字なども1文字と数える。長い文では打つたびに重くなるので、おおまかに数える
        static int Count(string text) => text.Length > 50_000 ? text.Length : new StringInfo(text).LengthInTextElements;
    }

    private void ShowLines()
    {
        NumberPart.Visibility = LineMarks.HasNumber(PrefixBox.Text) || LineMarks.HasNumber(SuffixBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        Quietly(() => DownButton.IsChecked = NumberIn(StepBox) < 0);
        LineNote.Text = _lines is { } work
            ? $"{(work.Whole ? "" : "選んだ")}{work.Count}行に足しています"
            : "%n は番号、%3n は 001 のような番号になります。行を選んでおくと、その行だけに足します";
    }
}
