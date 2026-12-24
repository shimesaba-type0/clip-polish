using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipPolish.Core;

namespace ClipPolish;

/// <summary>画像の読み書き。どれも UI スレッドの外で呼べる(返す画像は Freeze 済み)。</summary>
internal static class Images
{
    private const double ThumbWidth = 860;
    private const double ThumbHeight = 1200;
    private const int MaxThumbs = 40;

    /// <summary>最近使った小さい画像。広げた画像は大きいので、決まった数だけ持つ。前が新しい。</summary>
    private static readonly LinkedList<(Guid Id, BitmapSource Image)> Thumbs = [];

    /// <summary>クリップボードの中身を履歴の1件にする。画像として読めなければ null。</summary>
    public static ClipItem? ToItem(RawImage raw, string title, string app, DateTimeOffset at)
    {
        BitmapSource? image = null;
        if (raw.Png is not null)
        {
            image = TryDecode(raw.Png);
        }

        if (image is null && raw.Dib is not null && Dib.ToBmp(raw.Dib) is { } bmp)
        {
            image = TryDecode(bmp);
        }

        if (image is null)
        {
            return null;
        }

        var png = raw.Png is not null ? raw.Png : ToPng(image);
        var item = ClipItem.FromImage(png, Pixels(image), image.PixelWidth, image.PixelHeight, title, app, at);
        Thumb(item);
        return item;
    }

    public static ClipItem FromBitmap(BitmapSource image, string title, string app, DateTimeOffset at)
    {
        var item = ClipItem.FromImage(ToPng(image), Pixels(image), image.PixelWidth, image.PixelHeight, title, app, at);
        Thumb(item);
        return item;
    }

    public static BitmapSource Decode(byte[] data, int maxWidth = 0)
    {
        using var stream = new MemoryStream(data);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (maxWidth > 0)
        {
            image.DecodePixelWidth = maxWidth;
        }

        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>一覧に出す小さい画像。</summary>
    public static BitmapSource Thumb(ClipItem item)
    {
        lock (Thumbs)
        {
            for (var n = Thumbs.First; n is not null; n = n.Next)
            {
                if (n.Value.Id == item.Id)
                {
                    Thumbs.Remove(n);
                    Thumbs.AddFirst(n);
                    return n.Value.Image;
                }
            }
        }

        var scale = Math.Min(ThumbWidth / item.PixelWidth, ThumbHeight / item.PixelHeight);
        var image = Decode(item.Png!, scale < 1 ? Math.Max(1, (int)(item.PixelWidth * scale)) : 0);
        lock (Thumbs)
        {
            Thumbs.AddFirst((item.Id, image));
            if (Thumbs.Count > MaxThumbs)
            {
                Thumbs.RemoveLast();
            }
        }

        return image;
    }

    /// <summary>履歴から消えたものの画像を手放す。</summary>
    public static void KeepThumbs(Func<Guid, bool> alive)
    {
        lock (Thumbs)
        {
            foreach (var gone in Thumbs.Where(t => !alive(t.Id)).ToList())
            {
                Thumbs.Remove(gone);
            }
        }
    }

    public static BitmapSource Crop(BitmapSource image, int x, int y, int width, int height)
    {
        var pixels = new byte[checked(width * height * 4)];
        AsBgra(image).CopyPixels(new Int32Rect(x, y, width, height), pixels, width * 4, 0);

        // 元の大きな画像を抱え続けないよう、写しを作る
        var cut = BitmapSource.Create(width, height, image.DpiX, image.DpiY, PixelFormats.Bgra32, null, pixels, width * 4);
        cut.Freeze();
        return cut;
    }

    public static byte[] ToDib(byte[] png)
    {
        var image = Decode(png);
        return Dib.FromBgra(Pixels(image), image.PixelWidth, image.PixelHeight);
    }

    private static BitmapSource? TryDecode(byte[] data)
    {
        try
        {
            return Decode(data);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static byte[] ToPng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Pixels(BitmapSource image)
    {
        var pixels = new byte[checked(image.PixelWidth * image.PixelHeight * 4)];
        AsBgra(image).CopyPixels(pixels, image.PixelWidth * 4, 0);
        return pixels;
    }

    private static BitmapSource AsBgra(BitmapSource image) =>
        image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
}

internal sealed record RawImage(byte[]? Png, byte[]? Dib);
