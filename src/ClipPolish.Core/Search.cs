using System.Text;

namespace ClipPolish.Core;

public static class Search
{
    /// <summary>全角・半角と大文字・小文字の違いをならす。</summary>
    public static string Normalize(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            // 壊れた文字(片方だけのサロゲート)が混ざると Normalize は失敗する
            return text.ToLowerInvariant();
        }
    }

    public static string[] Terms(string query) =>
        Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public static bool Matches(ClipItem item, ClipKind? kind, string[] terms) =>
        (kind is null || item.Kind == kind) && terms.All(t => item.SearchText.Contains(t, StringComparison.Ordinal));

    /// <summary>ピンを上に、残りを新しい順に並べて返す。</summary>
    public static List<ClipItem> Run(IEnumerable<ClipItem> items, ClipKind? kind, string query)
    {
        var terms = Terms(query);
        var hits = items.Where(i => Matches(i, kind, terms)).ToList();
        return [.. hits.Where(i => i.Pinned), .. hits.Where(i => !i.Pinned)];
    }

    /// <summary>
    /// 一致した所を (始まり, 長さ) で返す。ならした文字の長さが元と変わる場合は、位置がずれるので何も返さない。
    /// </summary>
    public static (int Start, int Length)? FirstHit(string text, string query)
    {
        var terms = Terms(query);
        if (terms.Length == 0)
        {
            return null;
        }

        var normal = Normalize(text);
        if (normal.Length != text.Length)
        {
            return null;
        }

        var at = normal.IndexOf(terms[0], StringComparison.Ordinal);
        return at < 0 ? null : (at, terms[0].Length);
    }
}
