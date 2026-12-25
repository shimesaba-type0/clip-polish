using System.Text;
using System.Text.RegularExpressions;

namespace ClipPolish.Core;

/// <summary>
/// 定型文の変数。{{宛名}} は貼る前に聞き、{{場所:本社}} は「本社」を初めの値にして聞く。
/// {{今日}} と {{時刻}} は聞かずに、貼るときの日付と時刻に変わる。
/// </summary>
public static partial class Snippet
{
    private const int TitleLength = 24;

    /// <summary>貼る前に聞く欄。</summary>
    public sealed record Field(string Name, string Default);

    /// <summary>文を区切った1つ。Name がなければ、ただの文字。</summary>
    /// <param name="Auto">聞かずに埋まる変数。Text には埋めた後の文字が入る。</param>
    public sealed record Piece(string Text, string? Name = null, bool Auto = false);

    public static bool HasVariables(string text) => text.Contains("{{", StringComparison.Ordinal) && Variable().Matches(text).Any(m => Parse(m) is not null);

    /// <summary>元の文にはなかった変数があるか。</summary>
    public static bool Adds(string text, string original)
    {
        var known = Written(original).CountBy(v => v).ToDictionary();
        return Written(text).CountBy(v => v).Any(v => v.Value > known.GetValueOrDefault(v.Key));

        static IEnumerable<string> Written(string text) => Variable().Matches(text).Where(m => Parse(m) is not null).Select(m => m.Value);
    }

    /// <summary>範囲にかかっている変数の、名前の場所。変数の外なら null。</summary>
    public static (int Start, int Length)? NameAt(string text, int start, int length)
    {
        foreach (Match m in Variable().Matches(text))
        {
            if (Parse(m) is { } f && start < m.Index + m.Length && start + length > m.Index)
            {
                return (text.IndexOf(f.Name, m.Index + 2, StringComparison.Ordinal), f.Name.Length);
            }
        }

        return null;
    }

    /// <summary>聞く欄を、出てくる順に1つずつ。同じ名前がいくつあっても1回だけ聞く。</summary>
    public static IReadOnlyList<Field> Fields(string text)
    {
        var fields = new List<Field>();
        foreach (Match m in Variable().Matches(text))
        {
            if (Parse(m) is not { } f || IsAuto(f.Name))
            {
                continue;
            }

            var at = fields.FindIndex(x => x.Name == f.Name);
            if (at < 0)
            {
                fields.Add(f);
            }
            else if (fields[at].Default.Length == 0)
            {
                fields[at] = f;
            }
        }

        return fields;
    }

    public static IReadOnlyList<Piece> Pieces(string text, DateTime now)
    {
        var pieces = new List<Piece>();
        var at = 0;
        foreach (Match m in Variable().Matches(text))
        {
            if (Parse(m) is not { } f)
            {
                continue;
            }

            if (m.Index > at)
            {
                pieces.Add(new Piece(text[at..m.Index]));
            }

            pieces.Add(Auto(f.Name, now) is { } value ? new Piece(value, f.Name, Auto: true) : new Piece("", f.Name));
            at = m.Index + m.Length;
        }

        if (at < text.Length)
        {
            pieces.Add(new Piece(text[at..]));
        }

        return pieces;
    }

    /// <summary>変数を埋めた文。値のない変数は空になる。値の中の {{ }} は、変数とは見なさない。</summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values, DateTime now) =>
        string.Concat(Pieces(text, now).Select(p => p is { Name: { } name, Auto: false } ? values.GetValueOrDefault(name, "") : p.Text));

    /// <summary>一覧に出す見出し。最初の空でない行から作り、変数の所は初めの値か名前にする。</summary>
    public static string TitleOf(string text)
    {
        foreach (var (body, _) in TextLines.Split(text))
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                continue;
            }

            var line = Variable().Replace(body, m => Parse(m) is { } f ? f.Default.Length > 0 && !IsAuto(f.Name) ? f.Default : f.Name : m.Value).Trim();
            if (line.Length > TitleLength)
            {
                // 絵文字などの2文字組の途中で切らない
                line = line[..(char.IsHighSurrogate(line[TitleLength - 1]) ? TitleLength - 1 : TitleLength)];
            }

            return line;
        }

        return "";
    }

    /// <summary>選んだ文字を、変数の初めの値にできるか。</summary>
    public static bool CanBeDefault(string text) => text.Length <= 300 && text.IndexOfAny(['{', '}', '\r', '\n']) < 0;

    /// <summary>「変数1」のような、まだ使っていない名前。</summary>
    public static string NewName(string text)
    {
        var used = Fields(text).Select(f => f.Name).ToHashSet();
        var n = 1;
        while (used.Contains($"変数{n}"))
        {
            n++;
        }

        return $"変数{n}";
    }

    private static bool IsAuto(string name) => name is "今日" or "時刻";

    private static string? Auto(string name, DateTime now) => name switch
    {
        "今日" => $"{now.Month}月{now.Day}日({"日月火水木金土"[(int)now.DayOfWeek]})",
        "時刻" => $"{now.Hour}:{now.Minute:00}",
        _ => null,
    };

    /// <returns>名前が空なら、変数ではないので null。</returns>
    private static Field? Parse(Match m)
    {
        var inner = m.Groups[1].Value;
        var colon = inner.IndexOfAny([':', '：']);
        var name = (colon < 0 ? inner : inner[..colon]).Trim();
        return name.Length == 0 ? null : new Field(name, colon < 0 ? "" : inner[(colon + 1)..]);
    }

    // 長さに上限があるので、{{ だけが並ぶ長い文でも重くならない
    [GeneratedRegex(@"\{\{([^{}\r\n]{1,400})\}\}")]
    private static partial Regex Variable();
}
