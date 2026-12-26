using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>一覧の1行。表示用で、絞り込むたびに作り直す。</summary>
public sealed class Row(ClipItem item, string query, string header, string headerNote) : INotifyPropertyChanged
{
    private const int PreviewLength = 1500;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ClipItem Item => item;
    public string Query => query;

    /// <summary>この行の上に出す見出し。空なら出さない。</summary>
    public string Header => header;
    public string HeaderNote => headerNote;
    public Visibility HeaderVisibility => Show(header.Length > 0);
    public Visibility HeaderPinVisibility => Show(item.Pinned);

    public string Label => item.Label;

    public string Sub
    {
        get
        {
            var parts = new List<string>();
            if (item.App.Length > 0) parts.Add(item.App);
            parts.Add(item.Pinned ? "消えません" : Ago.Of(item.At, DateTimeOffset.Now));
            if (item.Kind == ClipKind.Image) parts.Add($"{item.PixelWidth} × {item.PixelHeight}");
            if (item.IsTemplate) parts.Add("変数あり");
            return string.Join("・", parts);
        }
    }

    public string Icon => item.Kind.ToString();
    public Visibility IconVisibility => Show(item.Kind != ClipKind.Image);
    public BitmapSource? Thumb => item.Kind == ClipKind.Image ? Images.Thumb(item) : null;

    /// <summary>横長の画像は枠いっぱいに、縦長や真四角の画像は全体が見えるように出す。</summary>
    public Stretch ThumbStretch => item.PixelWidth > item.PixelHeight * 1.3 ? Stretch.UniformToFill : Stretch.Uniform;
    public Visibility BigImageVisibility => Show(item.Kind == ClipKind.Image);

    public string Preview
    {
        get
        {
            // 長いログの写しを丸ごと作らないよう、先に短くする
            var text = item.Text.AsSpan().TrimStart();
            return text[..Math.Min(text.Length, PreviewLength)].TrimEnd().ToString();
        }
    }

    public Visibility BigTextVisibility => Show(item.Kind != ClipKind.Image && (item.Label != item.Text || item.Text.Length > 34));
    public Visibility PlainVisibility => Show(item.HasFormatting || item.Kind == ClipKind.File);
    public Visibility PolishVisibility => Show(item.Kind != ClipKind.File);
    public string PinName => item.Pinned ? "ピンを外す (Alt+P)" : "ピン留め (Alt+P)";

    // ヒントは、1行目が名前とキー、2行目が忘れたときのための説明
    public string PinTip => $"{PinName}\n{(item.Pinned ? "ふつうの履歴に戻す" : "いつも上に置き、電源を切っても残す")}";
    public string PasteTip => $"貼る (Enter)\n{(item.IsTemplate ? "変数を埋めてから貼り付ける" : "そのまま貼り付ける")}";
    public string PlainTip => $"書式なしで貼る (Shift+Enter)\n{(item.Kind == ClipKind.File ? "ファイルの場所を文字で貼る" : "色や太字を外し、文字だけ貼る")}";

    public void UpdateTime() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Sub)));

    private static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
}
