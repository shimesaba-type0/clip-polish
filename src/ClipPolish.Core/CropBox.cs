namespace ClipPolish.Core;

/// <summary>切り抜きの枠。単位は画像の画素。</summary>
public readonly record struct CropBox(double X, double Y, double Width, double Height)
{
    public const double Min = 8;

    public double Right => X + Width;
    public double Bottom => Y + Height;

    public static CropBox Full(int width, int height) => new(0, 0, width, height);

    public bool Trims(int width, int height)
    {
        var (_, _, w, h) = ToPixels(width, height);
        return w < width || h < height;
    }

    public CropBox Move(double dx, double dy, int width, int height) => this with
    {
        X = Math.Clamp(X + dx, 0, width - Width),
        Y = Math.Clamp(Y + dy, 0, height - Height),
    };

    /// <summary>右下の角だけを動かして大きさを変える。Shift+矢印キー用。</summary>
    public CropBox Grow(double dw, double dh, int width, int height) => Drag("se", dw, dh, width, height);

    /// <param name="handle">つまみの場所。n・s・e・w の組み合わせ。</param>
    public CropBox Drag(string handle, double dx, double dy, int width, int height)
    {
        double l = X, t = Y, r = Right, b = Bottom;
        double minW = Math.Min(Min, width), minH = Math.Min(Min, height);
        if (handle.Contains('w')) l = Math.Clamp(l + dx, 0, Math.Max(0, r - minW));
        if (handle.Contains('e')) r = Math.Clamp(r + dx, Math.Min(width, l + minW), width);
        if (handle.Contains('n')) t = Math.Clamp(t + dy, 0, Math.Max(0, b - minH));
        if (handle.Contains('s')) b = Math.Clamp(b + dy, Math.Min(height, t + minH), height);
        return new CropBox(l, t, r - l, b - t);
    }

    /// <summary>2点を結ぶ新しい枠。小さすぎるときは null。</summary>
    public static CropBox? Between(double x1, double y1, double x2, double y2, int width, int height)
    {
        x1 = Math.Clamp(x1, 0, width);
        x2 = Math.Clamp(x2, 0, width);
        y1 = Math.Clamp(y1, 0, height);
        y2 = Math.Clamp(y2, 0, height);
        var box = new CropBox(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x1 - x2), Math.Abs(y1 - y2));
        return box.Width < Math.Min(Min, width) || box.Height < Math.Min(Min, height) ? null : box;
    }

    /// <summary>実際に切り出す整数の範囲。画像の外には出ない。</summary>
    public (int X, int Y, int Width, int Height) ToPixels(int width, int height)
    {
        var x = Math.Clamp((int)Math.Round(X), 0, width - 1);
        var y = Math.Clamp((int)Math.Round(Y), 0, height - 1);
        var w = Math.Clamp((int)Math.Round(Right) - x, 1, width - x);
        var h = Math.Clamp((int)Math.Round(Bottom) - y, 1, height - y);
        return (x, y, w, h);
    }
}
