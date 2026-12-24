using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>貼る前に画像を切り抜く画面。</summary>
public partial class CropView : UserControl
{
    private const double Grip = 15;
    private static readonly string[] HandleNames = ["nw", "n", "ne", "e", "se", "s", "sw", "w"];

    /// <summary>途中の状態。一覧に戻っても、開き直せば続きから直せる。</summary>
    private readonly Dictionary<Guid, UndoStack<BitmapSource>> _drafts = [];

    private PanelWindow _panel = null!;
    private ClipItem? _item;
    private UndoStack<BitmapSource>? _states;
    private CropBox _box;
    private double _scale = 1;
    private Point _origin;
    private Drag? _drag;

    public CropView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => _panel.BackToPick();
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        CropButton.Click += (_, _) => ApplyCrop();
        PasteButton.Click += (_, _) => Paste();
        Stage.SizeChanged += (_, _) => Layout();
        Stage.MouseLeftButtonDown += OnDown;
        Stage.MouseMove += OnMove;
        Stage.MouseLeftButtonUp += (_, _) => EndDrag();
        Stage.LostMouseCapture += (_, _) => _drag = null;
    }

    private sealed record Drag(string Kind, Point Start, CropBox Box);

    private int W => _states?.Current.PixelWidth ?? 1;
    private int H => _states?.Current.PixelHeight ?? 1;

    internal void Attach(PanelWindow panel) => _panel = panel;

    internal void Load(ClipItem item)
    {
        if (!_drafts.TryGetValue(item.Id, out var states))
        {
            states = _drafts[item.Id] = new UndoStack<BitmapSource>(Images.Decode(item.Png!));
        }

        (_item, _states) = (item, states);
        TitleText.Text = item.Title;
        ShowState();
    }

    /// <summary>画面を離れる。何もしていなければ、広げた画像を手放す。</summary>
    internal void Release()
    {
        if (_item is not null && _states is { CanUndo: false, CanRedo: false })
        {
            _drafts.Remove(_item.Id);
        }

        (_item, _states, _drag) = (null, null, null);
        Picture.Source = null;
    }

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
        if (mods == ModifierKeys.Control && key == Key.Enter)
        {
            Paste();
            return true;
        }

        if (key is Key.Enter or Key.Space && mods == ModifierKeys.None && Keyboard.FocusedElement is ButtonBase)
        {
            return false;
        }

        var step = key switch
        {
            Key.Left => new Vector(-1, 0),
            Key.Right => new Vector(1, 0),
            Key.Up => new Vector(0, -1),
            Key.Down => new Vector(0, 1),
            _ => default,
        };
        if (step != default && mods is ModifierKeys.None or ModifierKeys.Shift)
        {
            _box = mods == ModifierKeys.Shift ? _box.Grow(step.X, step.Y, W, H) : _box.Move(step.X, step.Y, W, H);
            DrawBox();
            return true;
        }

        switch (key)
        {
            case Key.Escape:
                if (_drag is { } drag)
                {
                    _box = drag.Box;
                    EndDrag();
                    DrawBox();
                }
                else
                {
                    _panel.BackToPick();
                }

                return true;
            case Key.Enter when mods == ModifierKeys.None:
                if (!ApplyCrop())
                {
                    Paste();
                }

                return true;
            case Key.Z when mods == ModifierKeys.Control:
                Undo();
                return true;
            case Key.Y when mods == ModifierKeys.Control:
            case Key.Z when mods == (ModifierKeys.Control | ModifierKeys.Shift):
                Redo();
                return true;
            default:
                return false;
        }
    }

    private void Undo()
    {
        if (_states?.Undo() == true)
        {
            ShowState();
        }
    }

    private void Redo()
    {
        if (_states?.Redo() == true)
        {
            ShowState();
        }
    }

    private bool ApplyCrop()
    {
        if (_states is null || !_box.Trims(W, H))
        {
            return false;
        }

        var (x, y, w, h) = _box.ToPixels(W, H);
        _states.Push(Images.Crop(_states.Current, x, y, w, h));
        ShowState();
        return true;
    }

    private void Paste()
    {
        ApplyCrop();
        if (_item is not null && _states is not null)
        {
            _panel.PasteImage(_item, _states.CanUndo ? _states.Current : null);
        }
    }

    private void ShowState()
    {
        if (_states is null)
        {
            return;
        }

        Picture.Source = _states.Current;
        SizeText.Text = $"{W} × {H}";
        UndoButton.IsEnabled = _states.CanUndo;
        RedoButton.IsEnabled = _states.CanRedo;
        _box = CropBox.Full(W, H);
        Layout();

        // 使えなくなったボタンにフォーカスが残ると、矢印キーが効かなくなる
        Focus();
    }

    private void Layout()
    {
        if (_states is null || Stage.ActualWidth < 1 || Stage.ActualHeight < 1)
        {
            return;
        }

        // 小さい画像は 1.5 倍までにして、ぼやけすぎないようにする
        _scale = Math.Max(0.01, Math.Min(1.5, Math.Min((Stage.ActualWidth - 32) / W, (Stage.ActualHeight - 32) / H)));
        _origin = new Point(Math.Round((Stage.ActualWidth - W * _scale) / 2), Math.Round((Stage.ActualHeight - H * _scale) / 2));
        foreach (var e in new FrameworkElement[] { Checker, Picture })
        {
            Canvas.SetLeft(e, _origin.X);
            Canvas.SetTop(e, _origin.Y);
            e.Width = W * _scale;
            e.Height = H * _scale;
        }

        DrawBox();
    }

    private void DrawBox()
    {
        var box = OnScreen(_box);
        var all = new RectangleGeometry(OnScreen(CropBox.Full(W, H)));
        Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(box));
        Frame.Data = new RectangleGeometry(box);
        var grips = new GeometryGroup();
        foreach (var name in HandleNames)
        {
            var p = HandleAt(box, name);
            grips.Children.Add(new RectangleGeometry(new Rect(p.X - 6, p.Y - 6, 12, 12), 3, 3));
        }

        Handles.Data = grips;
        var (_, _, w, h) = _box.ToPixels(W, H);
        BoxText.Text = $"{w} × {h}";
        Canvas.SetLeft(BoxLabel, box.X + 10);
        Canvas.SetTop(BoxLabel, box.Y + 10);
        CropButton.IsEnabled = _box.Trims(W, H);
    }

    private Rect OnScreen(CropBox b) => new(_origin.X + b.X * _scale, _origin.Y + b.Y * _scale, b.Width * _scale, b.Height * _scale);

    private static Point HandleAt(Rect r, string name) => new(
        name.Contains('w') ? r.Left : name.Contains('e') ? r.Right : r.X + r.Width / 2,
        name.Contains('n') ? r.Top : name.Contains('s') ? r.Bottom : r.Y + r.Height / 2);

    /// <summary>その点で始まる操作。つまみ、枠の移動 (pan)、新しい枠 (new) のどれか。</summary>
    private string KindAt(Point p)
    {
        var box = OnScreen(_box);
        var near = HandleNames
            .Select(name => (name, gap: HandleAt(box, name) - p))
            .Where(x => Math.Abs(x.gap.X) <= Grip && Math.Abs(x.gap.Y) <= Grip)
            .OrderBy(x => x.gap.Length)
            .FirstOrDefault();
        return near.name ?? (box.Contains(p) && _box.Trims(W, H) ? "pan" : "new");
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (_states is null)
        {
            return;
        }

        var p = e.GetPosition(Stage);
        _drag = new Drag(KindAt(p), p, _box);
        Stage.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_states is null)
        {
            return;
        }

        var p = e.GetPosition(Stage);
        if (_drag is not { } drag)
        {
            Stage.Cursor = KindAt(p) switch
            {
                "nw" or "se" => Cursors.SizeNWSE,
                "ne" or "sw" => Cursors.SizeNESW,
                "n" or "s" => Cursors.SizeNS,
                "e" or "w" => Cursors.SizeWE,
                "pan" => Cursors.SizeAll,
                _ => Cursors.Cross,
            };
            return;
        }

        var dx = (p.X - drag.Start.X) / _scale;
        var dy = (p.Y - drag.Start.Y) / _scale;
        _box = drag.Kind switch
        {
            "pan" => drag.Box.Move(dx, dy, W, H),
            "new" => CropBox.Between(
                (drag.Start.X - _origin.X) / _scale, (drag.Start.Y - _origin.Y) / _scale,
                (p.X - _origin.X) / _scale, (p.Y - _origin.Y) / _scale, W, H) ?? _box,
            var handle => drag.Box.Drag(handle, dx, dy, W, H),
        };
        DrawBox();
    }

    private void EndDrag()
    {
        _drag = null;
        Stage.ReleaseMouseCapture();
    }
}
