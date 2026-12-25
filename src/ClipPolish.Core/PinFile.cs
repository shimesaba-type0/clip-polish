using System.Text.Json;

namespace ClipPolish.Core;

/// <summary>ピンの保存先。中身は渡された関数で暗号化してから書く。</summary>
public sealed class PinFile(string path, Func<byte[], byte[]> protect, Func<byte[], byte[]> unprotect)
{
    /// <summary>
    /// 読めなかったファイルは上書きせず、名前を変えて残す。
    /// </summary>
    /// <returns>読めたピンと、読めずに退避したファイルの場所。</returns>
    public (List<ClipItem> Pins, string? Broken) Load()
    {
        if (!File.Exists(path))
        {
            return ([], null);
        }

        try
        {
            var json = unprotect(File.ReadAllBytes(path));
            var pins = JsonSerializer.Deserialize<List<ClipItem>>(json) ?? [];
            pins.ForEach(p => p.Pinned = true);
            return (pins, null);
        }
        catch (Exception e) when (e is not (IOException or UnauthorizedAccessException))
        {
            var aside = $"{path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(path, aside, overwrite: true);
            return ([], aside);
        }
    }

    public void Save(IEnumerable<ClipItem> items)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(items.Where(i => i.Pinned).ToList());
        AtomicFile.Write(path, protect(json));
    }
}

public static class AtomicFile
{
    /// <summary>書いている途中で落ちても、元のファイルが壊れないように書く。</summary>
    public static void Write(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            f.Write(data);
            f.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}
