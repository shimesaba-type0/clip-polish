using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using ClipPolish.Core;

namespace ClipPolish.Win32;

/// <summary>クリップボードから読み取った生の中身。</summary>
internal sealed record RawClip(string? Text, byte[]? Html, byte[]? Rtf, byte[]? Png, byte[]? Dib, IReadOnlyList<string> Files)
{
    // 下の2つは中身が同じなので、== ではなく ReferenceEquals で見分ける

    /// <summary>履歴に残さないもの。</summary>
    public static readonly RawClip Skip = new(null, null, null, null, null, []);

    /// <summary>文字が大きすぎて残せないもの。</summary>
    public static readonly RawClip TooLong = new(null, null, null, null, null, []);
}

/// <summary>
/// クリップボードの読み書き。ほかのアプリが使っている間は開けないので、呼ぶ側で時間をおいてやり直す。
/// </summary>
internal static class ClipboardAccess
{
    private const uint CF_DIB = 8;
    private const uint CF_UNICODETEXT = 13;
    private const uint CF_HDROP = 15;
    public const int MaxText = 64 * 1024 * 1024;
    private const int MaxRich = 5 * 1024 * 1024;

    private static readonly uint HtmlFormat = Native.RegisterClipboardFormat("HTML Format");
    private static readonly uint RtfFormat = Native.RegisterClipboardFormat("Rich Text Format");
    private static readonly uint PngFormat = Native.RegisterClipboardFormat("PNG");
    private static readonly uint DropEffect = Native.RegisterClipboardFormat("Preferred DropEffect");

    /// <param name="excluded">その窓からのコピーを残さないか。開いた後の、入れ替わらない持ち主で確かめる。</param>
    /// <returns>ほかのアプリが使っていて開けなければ null。</returns>
    public static RawClip? TryRead(IntPtr owner, Func<IntPtr, bool> excluded)
    {
        if (!Native.OpenClipboard(owner))
        {
            return null;
        }

        try
        {
            if (Exclusion.ByFormat(Has, ReadDword) || excluded(Native.GetClipboardOwner()))
            {
                return RawClip.Skip;
            }

            var files = Files();
            if (files.Count == 0 && SizeOf(CF_UNICODETEXT) > MaxText)
            {
                // 文字を絵として残してしまわないよう、ここで終える
                return RawClip.TooLong;
            }

            var text = Text();

            // 表計算などは頼まれてから絵を描くので、文字で足りるときは絵を求めない
            var wantImage = files.Count > 0 || string.IsNullOrWhiteSpace(text);
            var png = wantImage ? Bytes(PngFormat, int.MaxValue) : null;
            var dib = wantImage && png is null ? Bytes(CF_DIB, int.MaxValue) : null;
            return new RawClip(text, Bytes(HtmlFormat, MaxRich), Bytes(RtfFormat, MaxRich), png, dib, files);
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    /// <returns>開けなければ false。</returns>
    public static bool TryWrite(IntPtr owner, ClipItem item, bool plain, byte[]? dib)
    {
        if (!Native.OpenClipboard(owner))
        {
            return false;
        }

        try
        {
            if (!Native.EmptyClipboard())
            {
                throw new Win32Exception();
            }

            switch (item.Kind)
            {
                case ClipKind.Image:
                    Put(PngFormat, item.Png!);
                    if (dib is not null)
                    {
                        Put(CF_DIB, dib);
                    }

                    break;
                case ClipKind.File when !plain:
                    Put(CF_HDROP, DropFiles(item.FilePaths));
                    Put(DropEffect, [1, 0, 0, 0]);
                    PutText(string.Join("\r\n", item.FilePaths));
                    break;
                case ClipKind.File:
                    PutText(string.Join("\r\n", item.FilePaths));
                    break;
                default:
                    PutText(item.Text);
                    if (!plain)
                    {
                        if (item.Html is not null) Put(HtmlFormat, item.Html);
                        if (item.Rtf is not null) Put(RtfFormat, item.Rtf);
                    }

                    break;
            }

            return true;
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    private static bool Has(string name) => Native.IsClipboardFormatAvailable(Native.RegisterClipboardFormat(name));

    private static uint? ReadDword(string name) =>
        Bytes(Native.RegisterClipboardFormat(name), 64) is { Length: >= 4 } b ? BitConverter.ToUInt32(b) : null;

    private static string? Text()
    {
        if (Bytes(CF_UNICODETEXT, MaxText) is not { } b)
        {
            return null;
        }

        var s = Encoding.Unicode.GetString(b, 0, b.Length / 2 * 2);
        var end = s.IndexOf('\0');
        return end < 0 ? s : s[..end];
    }

    private static List<string> Files()
    {
        var list = new List<string>();
        var drop = Native.IsClipboardFormatAvailable(CF_HDROP) ? Native.GetClipboardData(CF_HDROP) : IntPtr.Zero;
        if (drop == IntPtr.Zero)
        {
            return list;
        }

        var count = Native.DragQueryFile(drop, uint.MaxValue, null, 0);
        for (uint i = 0; i < count; i++)
        {
            var name = new StringBuilder((int)Native.DragQueryFile(drop, i, null, 0) + 1);
            if (Native.DragQueryFile(drop, i, name, (uint)name.Capacity) > 0)
            {
                list.Add(name.ToString());
            }
        }

        return list;
    }

    private static ulong SizeOf(uint format) =>
        Native.IsClipboardFormatAvailable(format) && Native.GetClipboardData(format) is var mem && mem != IntPtr.Zero
            ? Native.GlobalSize(mem).ToUInt64()
            : 0;

    private static byte[]? Bytes(uint format, int max)
    {
        if (!Native.IsClipboardFormatAvailable(format))
        {
            return null;
        }

        var mem = Native.GetClipboardData(format);
        if (mem == IntPtr.Zero)
        {
            return null;
        }

        var size = Native.GlobalSize(mem).ToUInt64();
        if (size == 0 || size > (ulong)max)
        {
            return null;
        }

        var p = Native.GlobalLock(mem);
        if (p == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var data = new byte[(int)size];
            Marshal.Copy(p, data, 0, data.Length);
            return data;
        }
        finally
        {
            Native.GlobalUnlock(mem);
        }
    }

    private static void PutText(string text) => Put(CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0"));

    private static void Put(uint format, byte[] data)
    {
        var mem = Native.GlobalAlloc(0x0002, (UIntPtr)data.Length);
        if (mem == IntPtr.Zero)
        {
            throw new Win32Exception();
        }

        var p = Native.GlobalLock(mem);
        if (p == IntPtr.Zero)
        {
            Native.GlobalFree(mem);
            throw new Win32Exception();
        }

        Marshal.Copy(data, 0, p, data.Length);
        Native.GlobalUnlock(mem);

        // うまく渡せたら、このメモリは Windows のものになる
        if (Native.SetClipboardData(format, mem) == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            Native.GlobalFree(mem);
            throw new Win32Exception(error);
        }
    }

    /// <summary>エクスプローラーに貼れる形 (DROPFILES) にする。</summary>
    private static byte[] DropFiles(IReadOnlyList<string> paths)
    {
        var names = Encoding.Unicode.GetBytes(string.Concat(paths.Select(p => p + "\0")) + "\0");
        var data = new byte[20 + names.Length];
        BitConverter.TryWriteBytes(data.AsSpan(0), 20);
        BitConverter.TryWriteBytes(data.AsSpan(16), 1);
        names.CopyTo(data, 20);
        return data;
    }
}
