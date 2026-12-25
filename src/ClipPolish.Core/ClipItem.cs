using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace ClipPolish.Core;

public enum ClipKind
{
    Text,
    Image,
    Url,
    File,
}

/// <summary>履歴の1件。中身は変えず、並びとピンだけが変わる。</summary>
public sealed class ClipItem
{
    /// <summary>検索で見るのは先頭からこの文字数まで。長いログで検索が重くなったり、控えでメモリを使ったりしないようにする。</summary>
    public const int SearchLength = 200_000;

    private const int MaxUrlLength = 8_000;

    /// <summary>これより長いものは、変数を探さない。</summary>
    private const int MaxTemplateLength = 1_000_000;

    private string? _searchText;

    public Guid Id { get; init; } = Guid.NewGuid();
    public required ClipKind Kind { get; init; }
    public string Title { get; init; } = "";

    /// <summary>文字の中身。ファイルなら1行に1つのパス。画像なら空。</summary>
    public string Text { get; init; } = "";

    /// <summary>クリップボードの "HTML Format" をそのまま持つ。</summary>
    public byte[]? Html { get; init; }

    /// <summary>クリップボードの "Rich Text Format" をそのまま持つ。</summary>
    public byte[]? Rtf { get; init; }

    public byte[]? Png { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }

    /// <summary>コピー元のアプリの表示名。</summary>
    public string App { get; init; } = "";

    public DateTimeOffset At { get; set; }
    public bool Pinned { get; set; }

    /// <summary>同じ内容かどうかを見分ける値。</summary>
    public required string Hash { get; init; }

    [JsonIgnore]
    public bool HasFormatting => Html is not null || Rtf is not null;

    /// <summary>この1件が使うメモリの見積もり。検索用の控えも、まだ作っていなくても数える。</summary>
    [JsonIgnore]
    public long Bytes => Text.Length * 2L + Math.Min(Text.Length, SearchLength) * 2L + (Html?.Length ?? 0) + (Rtf?.Length ?? 0) + (Png?.Length ?? 0);

    [JsonIgnore]
    public IReadOnlyList<string> FilePaths =>
        Kind == ClipKind.File ? Text.Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];

    /// <summary>一覧の1行目に出す文字。</summary>
    [JsonIgnore]
    public string Label
    {
        get
        {
            if (Kind == ClipKind.File)
            {
                return string.Join("、", FilePaths.Select(FileName));
            }

            return Title.Length > 0 ? Title : OneLine(Text, 200);
        }
    }

    [JsonIgnore]
    public string SearchText => _searchText ??= Search.Normalize(string.Concat($"{Title}\n{App}\n{KindNames.Of(Kind)}\n", Text.AsSpan(0, Math.Min(Text.Length, SearchLength))));

    public static ClipItem FromText(string text, string app, DateTimeOffset at, byte[]? html = null, byte[]? rtf = null) => new()
    {
        Kind = IsUrl(text) ? ClipKind.Url : ClipKind.Text,
        Text = text,
        Html = html,
        Rtf = rtf,
        App = app,
        At = at,
        Hash = HashOf("text", MemoryMarshal.AsBytes(text.AsSpan())),
    };

    /// <summary>変数を使える定型文。ピンの1つとして残す。</summary>
    /// <param name="over">上書きする元。Id と時刻を引き継ぐ。</param>
    public static ClipItem FromSnippet(string text, DateTimeOffset at, ClipItem? over = null)
    {
        var plain = FromText(text, "定型文", over?.At ?? at);
        return new ClipItem
        {
            Id = over?.Id ?? plain.Id,
            Kind = plain.Kind,
            Title = plain.Kind == ClipKind.Url ? "" : Snippet.TitleOf(text),
            Text = text,
            App = plain.App,
            At = plain.At,
            Pinned = true,
            Hash = plain.Hash,
        };
    }

    /// <summary>貼る前に変数を埋めるもの。コピーしただけの {{ }} は、テンプレートやコードかもしれないので、ただの文字とみなす。</summary>
    [JsonIgnore]
    public bool IsTemplate => Pinned && Kind is (ClipKind.Text or ClipKind.Url) && Text.Length <= MaxTemplateLength && Snippet.HasVariables(Text);

    public static ClipItem FromFiles(IEnumerable<string> paths, string app, DateTimeOffset at)
    {
        var text = string.Join('\n', paths);
        return new ClipItem
        {
            Kind = ClipKind.File,
            Text = text,
            App = app,
            At = at,
            Hash = HashOf("file", MemoryMarshal.AsBytes(text.AsSpan())),
        };
    }

    /// <param name="pixels">見分けるための画素。圧縮の違いに左右されないよう PNG ではなく画素で比べる。</param>
    public static ClipItem FromImage(byte[] png, ReadOnlySpan<byte> pixels, int width, int height, string title, string app, DateTimeOffset at) => new()
    {
        Kind = ClipKind.Image,
        Title = title,
        Png = png,
        PixelWidth = width,
        PixelHeight = height,
        App = app,
        At = at,
        Hash = HashOf($"image:{width}x{height}", pixels),
    };

    public static bool IsUrl(string text)
    {
        if (text.Length > MaxUrlLength)
        {
            return false;
        }

        var t = text.Trim();
        return (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            && !t.Any(char.IsWhiteSpace)
            && Uri.TryCreate(t, UriKind.Absolute, out _);
    }

    public static string FileName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var name = trimmed[(trimmed.LastIndexOfAny(['\\', '/']) + 1)..];
        
        // ドライブそのもの(D:\)には名前がない
        return name.Length > 0 && !name.EndsWith(':') ? name : path;
    }

    private static string OneLine(string text, int max)
    {
        var b = new StringBuilder();
        var gap = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                gap = b.Length > 0;
                continue;
            }

            if (gap)
            {
                b.Append(' ');
                gap = false;
            }

            b.Append(c);
            if (b.Length >= max)
            {
                break;
            }
        }

        // 絵文字などの2文字組の途中で切らない
        if (b.Length > 0 && char.IsHighSurrogate(b[^1]))
        {
            b.Length--;
        }

        return b.ToString();
    }

    private static string HashOf(string tag, ReadOnlySpan<byte> data)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(Encoding.UTF8.GetBytes(tag));
        sha.AppendData([0]);
        sha.AppendData(data);
        return Convert.ToHexString(sha.GetHashAndReset());
    }
}

public static class KindNames
{
    public static string Of(ClipKind kind) => kind switch
    {
        ClipKind.Text => "文字",
        ClipKind.Image => "画像",
        ClipKind.Url => "リンク",
        ClipKind.File => "ファイル",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
