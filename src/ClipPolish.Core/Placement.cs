namespace ClipPolish.Core;

public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public bool Overlaps(RectI o) => X <= o.Right && o.X <= Right && Y < o.Bottom && o.Y < Bottom;
}

/// <summary>パネルを出す場所。単位は画面の画素で、余白は拡大率に合わせて広げる。</summary>
public static class Placement
{
    /// <summary>
    /// 左上がポインタの右少し下に来るように置く。画面からはみ出すか入力位置を隠すときは、ポインタの左側に置く。
    /// </summary>
    public static RectI NearMouse(int mouseX, int mouseY, int width, int height, RectI area, RectI? caret, double scale)
    {
        (width, height) = Fit(width, height, area, scale);
        int margin = Px(12, scale), gap = Px(14, scale), pad = Px(4, scale);
        var y = Clamp(mouseY + Px(18, scale), area.Y + margin, area.Bottom - height - margin);
        var right = mouseX + gap;
        var left = mouseX - gap - width;

        bool Fits(int x) => x >= area.X + margin && x + width <= area.Right - margin;
        bool Hides(int x) => caret is { } c && c.Overlaps(new RectI(x - pad, y, width + pad, height));

        var x = Fits(right) && !Hides(right) ? right
            : Fits(left) && !Hides(left) ? left
            : Fits(right) ? right
            : Fits(left) ? left
            : right;
        return new RectI(Clamp(x, area.X + margin, area.Right - width - margin), y, width, height);
    }

    /// <summary>入力位置のすぐ下に置く。下に入らなければ上に置く。</summary>
    public static RectI NearCaret(RectI caret, int width, int height, RectI area, double scale)
    {
        (width, height) = Fit(width, height, area, scale);
        int margin = Px(12, scale), gap = Px(8, scale);
        var below = caret.Bottom + gap;
        var above = caret.Y - gap - height;
        var y = below + height <= area.Bottom - margin || above < area.Y + margin ? below : above;
        return Inside(caret.X, y, width, height, area, margin);
    }

    public static RectI Center(int width, int height, RectI area, double scale)
    {
        (width, height) = Fit(width, height, area, scale);
        return new RectI(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    /// <summary>左上の場所を保ったまま、画面に収まるようにずらす。</summary>
    public static RectI KeepAt(int x, int y, int width, int height, RectI area, double scale)
    {
        (width, height) = Fit(width, height, area, scale);
        return Inside(x, y, width, height, area, Px(12, scale));
    }

    private static RectI Inside(int x, int y, int width, int height, RectI area, int margin) => new(
        Clamp(x, area.X + margin, area.Right - width - margin),
        Clamp(y, area.Y + margin, area.Bottom - height - margin),
        width,
        height);

    private static (int, int) Fit(int width, int height, RectI area, double scale) =>
        (Math.Min(width, area.Width - Px(24, scale)), Math.Min(height, area.Height - Px(24, scale)));

    private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(v, max));

    private static int Px(int dip, double scale) => (int)Math.Round(dip * scale);
}
