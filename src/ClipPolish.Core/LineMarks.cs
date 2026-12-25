using System.Text;
using System.Text.RegularExpressions;

namespace ClipPolish.Core;

/// <summary>
/// 各行の頭と末尾に足す文字と、その中の番号。
/// %n は 1、%3n は 001。%d、%03d も printf と同じ意味で通し、%% は % そのもの、{n} は %n と同じ。
/// </summary>
public static partial class LineMarks
{
    private const int MaxWidth = 12;

    /// <param name="first">足し始める行。0 から数える。</param>
    /// <param name="last">足し終わる行。この行も含む。</param>
    /// <returns>足した後の文字と、足した行の数。空の行には足さず、番号も進めない。</returns>
    public static (string Text, int Count) Apply(string text, string prefix, string suffix, long start = 1, long step = 1, int first = 0, int last = int.MaxValue)
    {
        var b = new StringBuilder(text.Length + 16);
        var count = 0;
        var at = 0;
        foreach (var (body, end) in TextLines.Split(text))
        {
            if (at >= first && at <= last && !string.IsNullOrWhiteSpace(body))
            {
                var n = start + count * step;
                b.Append(Fill(prefix, n)).Append(body).Append(Fill(suffix, n));
                count++;
            }
            else
            {
                b.Append(body);
            }

            b.Append(end);
            at++;
        }

        return (b.ToString(), count);
    }

    public static bool HasNumber(string mark) => Number().Matches(mark).Any(m => m.Value != "%%");

    public static string Fill(string mark, long n) => Number().Replace(mark, m =>
    {
        if (m.Value == "%%")
        {
            return "%";
        }

        var wide = m.Groups[1].Value;
        var width = Math.Min(wide.Length > 0 ? int.Parse(wide) : 0, MaxWidth);
        var sign = n < 0 ? "-" : "";
        var digits = Math.Abs(n).ToString();
        return m.Groups[2].Value == "d" && !wide.StartsWith('0')
            ? (sign + digits).PadLeft(width)
            : sign + digits.PadLeft(Math.Max(0, width - sign.Length), '0');
    });

    [GeneratedRegex(@"%%|%([0-9]?[0-9]?)([nd])|\{n\}")]
    private static partial Regex Number();
}
