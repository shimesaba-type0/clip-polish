using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ClipPolish;

/// <summary>24×24 の線画のアイコン。色はまわりの文字の色に合わせる。</summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Icon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Icon), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(
        nameof(Filled), typeof(bool), typeof(Icon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Dictionary<string, Geometry> Shapes = new()
    {
        ["Text"] = Parse("M5 7H19 M5 12H19 M5 17H13"),
        ["Image"] = Parse("M4 5H20V19H4Z M4 16L9 11L13 15L16 12L20 16 M15.5 9H15.6"),
        ["Url"] = Parse("M10 14A4 4 0 0 0 16 14.4L19 11.4A4 4 0 0 0 13.3 5.7L12.3 6.7 M14 10A4 4 0 0 0 8 9.6L5 12.6A4 4 0 0 0 10.7 18.3L11.7 17.3"),
        ["File"] = Parse("M6 3H14L18 7V21H6Z M14 3V7H18"),
        ["Pin"] = Parse("M9 4H15L14 10L17 13H7L10 10Z M12 13V20"),
        ["Paste"] = Parse("M9 5H5.5V20.5H18.5V5H15 M9 3H15V7H9Z M9 12H15 M9 16H13"),
        ["Plain"] = Parse("M4 5H16 M10 5V19 M15 14L21 20 M21 14L15 20"),
        ["Polish"] = Parse("M10.5 5L12.4 11.1L18.5 13L12.4 14.9L10.5 21L8.6 14.9L2.5 13L8.6 11.1Z M18.5 3V8 M16 5.5H21"),
        ["Close"] = Parse("M6 6L18 18 M18 6L6 18"),
        ["Back"] = Parse("M14 6L8 12L14 18"),
        ["Undo"] = Parse("M8 5L4 9L8 13 M4 9H14A5.5 5.5 0 0 1 14 20H11"),
        ["Redo"] = Parse("M16 5L20 9L16 13 M20 9H10A5.5 5.5 0 0 0 10 20H13"),
        ["Trash"] = Parse("M4 7H20 M9 7V4H15V7 M6 7L7 20H17L18 7 M10 11V16 M14 11V16"),
        ["Gear"] = Parse("M4 7H13 M17 7H20 M4 17H7 M11 17H20 M15 4.5V9.5 M9 14.5V19.5"),
        ["Camera"] = Parse("M4 8H8L9.5 5.5H14.5L16 8H20V19H4Z M12 10A3.2 3.2 0 1 0 12 16.4A3.2 3.2 0 1 0 12 10"),
        ["Down"] = Parse("M7 10L12 15L17 10"),
        ["Search"] = Parse("M10.5 4A6.5 6.5 0 1 0 10.5 17A6.5 6.5 0 1 0 10.5 4 M15.5 15.5L21 21"),
    };

    public Icon()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>線の中を塗りつぶす。入れてあることを示すときに使う。</summary>
    public bool Filled
    {
        get => (bool)GetValue(FilledProperty);
        set => SetValue(FilledProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(20, availableSize.Width), Math.Min(20, availableSize.Height));

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!Shapes.TryGetValue(Kind, out var shape))
        {
            return;
        }

        var scale = Math.Min(ActualWidth, ActualHeight) / 24;
        var pen = new Pen(Foreground, 1.7)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(Filled ? Foreground : null, pen, shape);
        drawingContext.Pop();
    }

    private static Geometry Parse(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }
}
