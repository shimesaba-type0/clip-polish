using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>履歴を探して選ぶ画面。文字の入力はいつも検索欄が受ける。</summary>
public partial class PickView : UserControl
{
    private static readonly ClipKind?[] KindOrder = [null, ClipKind.Text, ClipKind.Image, ClipKind.Url, ClipKind.File];

    private ClipKind? _kind;
    private Guid? _selected;
    private string _lastQuery = "";
    private PanelWindow _panel = null!;

    public PickView()
    {
        InitializeComponent();
        foreach (var kind in KindOrder)
        {
            var pill = new RadioButton
            {
                Content = kind is { } k ? KindNames.Of(k) : "すべて",
                Tag = kind,
                GroupName = "kind",
                Focusable = false,
                Style = (Style)FindResource("Pill"),
            };
            pill.Checked += (_, _) =>
            {
                _kind = kind;
                Refresh();
                if (_panel.IsActive)
                {
                    SearchBox.Focus();
                }
            };
            Kinds.Children.Add(pill);
        }

        SearchBox.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // 空なら選ぶ文字がないので、ウィンドウを動かすのに使える
            if (SearchBox.Text.Length == 0)
            {
                _panel.StartGrab(e);
            }
        };
        SearchBox.TextChanged += (_, _) => Refresh();
        CloseButton.Click += (_, _) => _panel.ClosePanel();
        StayPin.Click += (_, _) => _panel.SetStay(StayPin.IsChecked == true);
        GearButton.Click += (_, _) => _panel.ShowSettings();
        CaptureButton.Click += (_, _) => _panel.Shell.CaptureFromPanel(0);
        WaitButton.Click += (_, _) => OpenWaitMenu();
        Rows.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is Button { Tag: string action })
            {
                Act(action);
            }
        }));
        Rows.SelectionChanged += (_, _) =>
        {
            if (Rows.SelectedItem is Row row)
            {
                _selected = row.Item.Id;
            }
        };
    }

    internal void Attach(PanelWindow panel) => _panel = panel;

    private ClipItem? Current => (Rows.SelectedItem as Row)?.Item;

    /// <summary>開き直したときの状態に戻す。最後にコピーしたものが選ばれる。</summary>
    internal void Reset()
    {
        _selected = _panel.History.Items.FirstOrDefault(i => !i.Pinned)?.Id;
        SearchBox.Clear();
        SetKind(null);
        Refresh();
    }

    /// <summary>一覧が指している中身を手放す。</summary>
    internal void Release() => Rows.ItemsSource = null;

    /// <summary>次に並べ直すとき、これを選んだ状態にする。</summary>
    internal void Prefer(ClipItem item) => _selected = item.Id;

    internal void ShowStay(bool on) => StayPin.IsChecked = on;

    /// <summary>開いたままでも「何分前」が古くならないようにする。</summary>
    internal void UpdateTimes()
    {
        foreach (var row in Rows.Items.OfType<Row>())
        {
            row.UpdateTime();
        }
    }

    internal void FocusSearch() => SearchBox.Focus();

    internal void Refresh()
    {
        if (_panel is null)
        {
            return;
        }

        CaptureButton.ToolTip = $"画面を撮る ({_panel.Settings.CaptureKey})";
        var query = SearchBox.Text;
        Placeholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        var items = Search.Run(_panel.History.Items, _kind, query);
        var rows = new List<Row>();
        bool? group = null;
        foreach (var item in items)
        {
            var (header, note) = group == item.Pinned ? ("", "")
                : item.Pinned ? ("ピン留め", "")
                : ("履歴", KeepNote(_panel.Settings.Keep));
            group = item.Pinned;
            rows.Add(new Row(item, query, header, note));
        }

        var row = query.Trim().Length > 0 && query != _lastQuery
            ? rows.FirstOrDefault()
            : rows.Find(r => r.Item.Id == _selected) ?? rows.Find(r => !r.Item.Pinned) ?? rows.FirstOrDefault();
        _lastQuery = query;
        Rows.ItemsSource = rows;
        Rows.SelectedItem = row;
        Reveal(row);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = _panel.History.Items.Count == 0
            ? "履歴は空です。\nコピーすると、ここに並びます。"
            : "見つかりません。\n言葉を短くするか、種類を「すべて」に戻してください。";
    }

    /// <returns>このキーを使ったら true。</returns>
    internal bool OnKey(Key key, ModifierKeys mods)
    {
        var empty = SearchBox.Text.Length == 0;
        switch (key)
        {
            case Key.Down when mods == ModifierKeys.None:
                Step(1);
                return true;
            case Key.Up when mods == ModifierKeys.None:
                Step(-1);
                return true;
            case Key.PageDown when mods == ModifierKeys.None:
                Step(5, wrap: false);
                return true;
            case Key.PageUp when mods == ModifierKeys.None:
                Step(-5, wrap: false);
                return true;
            case Key.Enter when mods is ModifierKeys.None or ModifierKeys.Shift:
                Act(mods == ModifierKeys.Shift ? "plain" : "paste");
                return true;
            case Key.Tab when mods == ModifierKeys.None:
                Act("polish");
                return true;
            case Key.Tab:
                return true;
            case Key.Escape:
                if (empty)
                {
                    _panel.Dismiss();
                }
                else
                {
                    SearchBox.Clear();
                }

                return true;
            case Key.P when mods == ModifierKeys.Alt:
                Act("pin");
                return true;
            case Key.K when mods == ModifierKeys.Alt:
                _panel.SetStay(!_panel.Stay);
                return true;
            case >= Key.D1 and <= Key.D9 when mods == ModifierKeys.Alt:
                Select(key - Key.D1);
                return true;
            case Key.Left or Key.Right when empty && mods == ModifierKeys.None:
                var at = Array.IndexOf(KindOrder, _kind) + (key == Key.Right ? 1 : -1);
                SetKind(KindOrder[(at + KindOrder.Length) % KindOrder.Length]);
                return true;
            case Key.Delete when empty && mods == ModifierKeys.None:
                Act("delete");
                return true;
            case Key.Apps:
            case Key.F10 when mods == ModifierKeys.Shift:
                if (Rows.ItemContainerGenerator.ContainerFromItem(Rows.SelectedItem) is FrameworkElement container)
                {
                    OpenMenu(container, atMouse: false);
                }

                return true;
            default:
                return false;
        }
    }

    private static string KeepNote(KeepFor keep) => keep switch
    {
        KeepFor.TwoHours => "2時間で消えます",
        KeepFor.FourHours => "4時間で消えます",
        KeepFor.EightHours => "8時間で消えます",
        _ => "電源を切るまで残ります",
    };

    private void SetKind(ClipKind? kind) => ((RadioButton)Kinds.Children[Array.IndexOf(KindOrder, kind)]).IsChecked = true;

    private void Step(int by, bool wrap = true)
    {
        var n = Rows.Items.Count;
        if (n > 0)
        {
            var to = Rows.SelectedIndex + by;
            Select(wrap ? (to + n) % n : Math.Clamp(to, 0, n - 1));
        }
    }

    private void Select(int index)
    {
        if (index >= 0 && index < Rows.Items.Count)
        {
            Rows.SelectedIndex = index;
            Reveal(Rows.SelectedItem as Row);
        }
    }

    private void Reveal(Row? row)
    {
        if (row is null)
        {
            return;
        }

        Rows.ScrollIntoView(row);

        // 選んだ行は高さが増えるので、広がった後でもう一度合わせる
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (Rows.SelectedItem == row)
            {
                (Rows.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement)?.BringIntoView();
            }
        });
    }

    private void Act(string action)
    {
        if (action == "clear")
        {
            _panel.ClearHistory();
            return;
        }

        if (action == "settings")
        {
            _panel.ShowSettings();
            return;
        }

        if (Current is not { } item)
        {
            return;
        }

        switch (action)
        {
            case "paste":
                _panel.Send(item, plain: false);
                break;
            case "plain":
                _panel.Send(item, plain: true);
                break;
            case "polish":
                _panel.Polish(item);
                break;
            case "pin":
                _panel.TogglePin(item);
                break;
            case "delete":
                // 消した後は次の行を選んでおく。続けて消してもピンに移らないよう、同じ仲間を先に探す
                var rows = Rows.Items.OfType<Row>().ToList();
                var index = Rows.SelectedIndex;
                var next = new[] { rows.ElementAtOrDefault(index + 1), rows.ElementAtOrDefault(index - 1) }
                    .OfType<Row>()
                    .OrderByDescending(r => r.Item.Pinned == item.Pinned)
                    .FirstOrDefault();
                _selected = next?.Item.Id;
                _panel.Delete(item);
                break;
        }
    }

    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        var row = (ListBoxItem)sender;
        Rows.SelectedItem = row.DataContext;
        SearchBox.Focus();
        if (e.ClickCount == 2 && !IsInButton(e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
            Act("paste");
        }
    }

    private void OnRowRightClick(object sender, MouseButtonEventArgs e)
    {
        var row = (ListBoxItem)sender;
        Rows.SelectedItem = row.DataContext;
        e.Handled = true;
        OpenMenu(row, atMouse: true);
    }

    private void OpenMenu(FrameworkElement at, bool atMouse)
    {
        if (Current is not { } item)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = at, Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Center };
        void Add(string action, string icon, string text, string key)
        {
            var entry = new MenuItem { Header = text, InputGestureText = key, Icon = icon.Length > 0 ? new Icon { Kind = icon } : null };
            entry.Click += (_, _) => Act(action);
            menu.Items.Add(entry);
        }

        Add("paste", "Paste", "貼る", "Enter");
        if (item.HasFormatting || item.Kind == ClipKind.File)
        {
            Add("plain", "Plain", "書式なしで貼る", "Shift+Enter");
        }

        if (item.Kind != ClipKind.File)
        {
            Add("polish", "Polish", "磨く", "Tab");
        }

        Add("pin", "Pin", item.Pinned ? "ピンを外す" : "ピン留め", "Alt+P");
        Add("delete", "Trash", "消す", "Delete");
        Add("clear", "Trash", "ピン以外をすべて消す", "");
        Add("settings", "Gear", "設定", "Ctrl+,");
        menu.IsOpen = true;
    }

    private void OpenWaitMenu()
    {
        var menu = new ContextMenu { PlacementTarget = WaitButton, Placement = PlacementMode.Bottom };
        foreach (var seconds in new[] { 3, 5, 10 })
        {
            var entry = new MenuItem { Header = $"{seconds}秒待って撮る" };

            // メニューが閉じて、フォーカスを戻し終えてから始める
            entry.Click += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _panel.Shell.CaptureFromPanel(seconds));
            menu.Items.Add(entry);
        }

        menu.IsOpen = true;
    }

    private static bool IsInButton(DependencyObject? o)
    {
        while (o is Visual)
        {
            if (o is ButtonBase)
            {
                return true;
            }

            o = VisualTreeHelper.GetParent(o);
        }

        return false;
    }
}
