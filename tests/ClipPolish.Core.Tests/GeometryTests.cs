using System.Buffers.Binary;

namespace ClipPolish.Core.Tests;

public class GeometryTests
{
    private static readonly RectI Screen = new(0, 0, 1920, 1040);

    [Fact]
    public void パネルはポインタの右少し下に出る() =>
        Assert.Equal(new RectI(414, 218, 430, 600), Placement.NearMouse(400, 200, 430, 600, Screen, null, 1));

    [Fact]
    public void 右に入らなければ左に出る() =>
        Assert.Equal(1800 - 14 - 430, Placement.NearMouse(1800, 200, 430, 600, Screen, null, 1).X);

    [Fact]
    public void 入力位置を隠すなら左に出る()
    {
        var caret = new RectI(900, 400, 2, 20);
        var r = Placement.NearMouse(800, 300, 430, 600, Screen, caret, 1);
        Assert.Equal(800 - 14 - 430, r.X);
        Assert.False(r.Overlaps(caret));
    }

    [Theory]
    [InlineData(-1900, 5, 1.0)]
    [InlineData(-10, 1079, 1.5)]
    [InlineData(-960, 540, 2.0)]
    public void 左にある画面でもはみ出さない(int x, int y, double scale)
    {
        var area = new RectI(-1920, 0, 1920, 1080);
        var r = Placement.NearMouse(x, y, (int)(430 * scale), (int)(600 * scale), area, null, scale);
        Assert.InRange(r.X, area.X, area.Right - r.Width);
        Assert.InRange(r.Y, area.Y, area.Bottom - r.Height);
    }

    [Fact]
    public void 小さい画面では縮む()
    {
        var r = Placement.Center(940, 720, new RectI(0, 0, 800, 600), 1);
        Assert.Equal(new RectI(12, 12, 776, 576), r);
    }

    [Fact]
    public void 入力位置の下に入らなければ上に出る()
    {
        Assert.Equal(328, Placement.NearCaret(new RectI(100, 300, 2, 20), 430, 600, Screen, 1).Y);
        Assert.Equal(900 - 8 - 600, Placement.NearCaret(new RectI(100, 900, 2, 20), 430, 600, Screen, 1).Y);
    }

    [Fact]
    public void 枠は画像の外に出ない()
    {
        var c = new CropBox(10, 10, 50, 40);
        Assert.Equal(new CropBox(0, 10, 50, 40), c.Move(-99, 0, 100, 80));
        Assert.Equal(new CropBox(50, 40, 50, 40), c.Move(99, 99, 100, 80));
        Assert.Equal(new CropBox(10, 10, 90, 70), c.Drag("se", 999, 999, 100, 80));
        Assert.Equal(new CropBox(0, 0, 60, 50), c.Drag("nw", -999, -999, 100, 80));
        Assert.Equal(new CropBox(10, 10, 51, 40), c.Grow(1, 0, 100, 80));
    }

    [Fact]
    public void 枠はつぶれない()
    {
        var c = new CropBox(10, 10, 50, 40);
        Assert.Equal(CropBox.Min, c.Drag("w", 999, 0, 100, 80).Width);
        Assert.Equal(CropBox.Min, c.Drag("n", 0, 999, 100, 80).Height);
        Assert.Null(CropBox.Between(5, 5, 7, 60, 100, 80));
        Assert.Equal(new CropBox(5, 0, 55, 80), CropBox.Between(60, 200, 5, -3, 100, 80));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 300)]
    public void 小さい画像でも枠を動かせる(int w, int h)
    {
        var c = CropBox.Full(w, h);
        foreach (var d in new[] { "n", "s", "e", "w", "ne", "se", "sw", "nw" })
        {
            foreach (var m in new[] { -50, -1, 1, 50 })
            {
                var (x, y, cw, ch) = c.Drag(d, m, m, w, h).ToPixels(w, h);
                Assert.True(x >= 0 && y >= 0 && cw >= 1 && ch >= 1 && x + cw <= w && y + ch <= h);
            }
        }
    }

    [Fact]
    public void 全体の枠は切り抜きにならない()
    {
        Assert.False(CropBox.Full(100, 80).Trims(100, 80));
        Assert.True(new CropBox(0, 0, 99, 80).Trims(100, 80));
    }

    [Fact]
    public void 元に戻してから進むと_やり直しは消える()
    {
        var u = new UndoStack<int>(0);
        u.Push(1);
        u.Push(2);
        Assert.True(u.Undo());
        Assert.True(u.Undo());
        Assert.False(u.Undo());
        Assert.True(u.Redo());
        Assert.Equal(1, u.Current);
        u.Push(9);
        Assert.False(u.CanRedo);
        Assert.True(u.Undo());
        Assert.Equal(1, u.Current);
    }

    [Fact]
    public void 画素からDIBを作り_BMPとして読める形にする()
    {
        // 上の段が赤と半透明の黒、下の段が透明と青
        byte[] bgra = [0, 0, 255, 255, 0, 0, 0, 128, 1, 2, 3, 0, 255, 0, 0, 255];
        var dib = Dib.FromBgra(bgra, 2, 2);
        Assert.Equal(40 + 8 * 2, dib.Length);
        Assert.Equal([255, 255, 255, 255, 0, 0], dib[40..46]);
        Assert.Equal([0, 0, 255, 127, 127, 127], dib[48..54]);

        var bmp = Dib.ToBmp(dib)!;
        Assert.Equal("BM"u8.ToArray(), bmp[..2]);
        Assert.Equal(54, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10)));
    }

    [Theory]
    [InlineData(40, 32, 3, 0, 66)]
    [InlineData(40, 32, 0, 0, 54)]
    [InlineData(40, 8, 0, 0, 54 + 1024)]
    [InlineData(40, 8, 0, 16, 54 + 64)]
    [InlineData(124, 32, 3, 0, 138)]
    public void 画素の始まる場所を正しく出す(int header, short bits, int compression, int used, int offset)
    {
        var dib = new byte[header + 2000];
        BinaryPrimitives.WriteInt32LittleEndian(dib, header);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), bits);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(16), compression);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(32), used);
        Assert.Equal(offset, BinaryPrimitives.ReadInt32LittleEndian(Dib.ToBmp(dib)!.AsSpan(10)));
    }

    [Fact]
    public void 壊れたDIBは読まない()
    {
        Assert.Null(Dib.ToBmp([]));
        Assert.Null(Dib.ToBmp(new byte[60]));
        var big = new byte[60];
        BinaryPrimitives.WriteInt32LittleEndian(big, 9999);
        Assert.Null(Dib.ToBmp(big));
    }
}
