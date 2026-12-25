using System.Buffers.Binary;

namespace ClipPolish.Core;

/// <summary>クリップボードの CF_DIB と、ふつうの BMP・画素の列とを行き来する。</summary>
public static class Dib
{
    private const int FileHeader = 14;
    private const int InfoHeader = 40;

    /// <summary>先頭に 14 バイトのファイルヘッダーを足して、BMP ファイルとして読めるようにする。壊れていれば null。</summary>
    public static byte[]? ToBmp(byte[] dib)
    {
        if (dib.Length < InfoHeader)
        {
            return null;
        }

        var size = BinaryPrimitives.ReadInt32LittleEndian(dib);
        if (size < InfoHeader || size > dib.Length)
        {
            return null;
        }

        int bits = BinaryPrimitives.ReadInt16LittleEndian(dib.AsSpan(14));
        var compression = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(16));
        var used = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(32));
        if (used is < 0 or > 256)
        {
            // 色数の欄がおかしいものは、色数を使わない深さなら無視できる
            if (bits <= 8)
            {
                return null;
            }

            used = 0;
        }

        // 40 バイトのヘッダーのときだけ、色の割り当て(マスク)がヘッダーの外に続く
        var masks = size == InfoHeader ? compression switch { 3 => 12, 6 => 16, _ => 0 } : 0;
        var colors = used > 0 ? used : bits <= 8 ? 1 << bits : 0;
        var offset = FileHeader + size + masks + colors * 4;
        if (offset >= FileHeader + dib.Length)
        {
            return null;
        }

        var bmp = new byte[FileHeader + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), offset);
        dib.CopyTo(bmp, FileHeader);
        return bmp;
    }

    /// <summary>
    /// BGRA の画素から 24 ビットの CF_DIB を作る。透明な所は白で埋める。
    /// 透明を保てるアプリは、一緒に置く "PNG" のほうを読む。
    /// </summary>
    public static byte[] FromBgra(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (bgra.Length != (long)width * height * 4)
        {
            throw new ArgumentException("画素の数が大きさと合いません。", nameof(bgra));
        }

        var stride = checked((width * 3 + 3) / 4 * 4);
        var dib = new byte[checked(InfoHeader + stride * height)];
        var head = dib.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(head, InfoHeader);
        BinaryPrimitives.WriteInt32LittleEndian(head[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(head[8..], height);
        BinaryPrimitives.WriteInt16LittleEndian(head[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(head[14..], 24);
        BinaryPrimitives.WriteInt32LittleEndian(head[20..], stride * height);
        for (var y = 0; y < height; y++)
        {
            var from = bgra.Slice(y * width * 4, width * 4);
            var to = dib.AsSpan(InfoHeader + (height - 1 - y) * stride, stride);
            for (var x = 0; x < width; x++)
            {
                var a = from[x * 4 + 3];
                for (var c = 0; c < 3; c++)
                {
                    to[x * 3 + c] = (byte)((from[x * 4 + c] * a + 255 * (255 - a) + 127) / 255);
                }
            }
        }

        return dib;
    }
}
