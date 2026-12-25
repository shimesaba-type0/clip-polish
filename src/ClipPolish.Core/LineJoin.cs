using System.Text;
using System.Text.RegularExpressions;

namespace ClipPolish.Core;

/// <summary>
/// 文の途中で切れた改行をつなぐ。画面の幅で折り返された文をコピーしたときに使う。
/// 箇条書き、コード、表、短い行の並びは、つないで壊すより残すほうを選ぶ。
/// </summary>
public static partial class LineJoin
{
    /// <summary>これより短い行(半角で数えた幅)は、折り返しではなく、自分で改行したものとみなす。</summary>
    private const int MinWidth = 24;

    /// <summary>ひと続きの行のうち、いちばん長い行のこの割合まで届いていれば、折り返しとみなす。</summary>
    private const double Reach = 0.75;

    /// <param name="all">折り返しかどうかを見分けずに、空の行のほかはすべてつなぐ。行を選んで押したときに使う。</param>
    /// <returns>つないだ文と、つないだ改行の数。</returns>
    public static (string Text, int Count) Run(string text, bool all = false)
    {
        var lines = TextLines.Split(text);
        var blocks = all ? [] : Blocks(lines);
        var b = new StringBuilder(text.Length);
        var count = 0;
        var fenced = false;
        var joined = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var body = lines[i].Body;
            var fence = body.AsSpan().TrimStart().StartsWith("```", StringComparison.Ordinal);
            fenced ^= fence;
            var piece = joined ? body.TrimStart() : body;
            var next = i + 1 < lines.Count ? lines[i + 1].Body : "";
            joined = !string.IsNullOrWhiteSpace(body) && !string.IsNullOrWhiteSpace(next)
                && (all || (!fenced && !fence && Wrapped(body, next, blocks[i])));
            if (!joined)
            {
                b.Append(piece).Append(lines[i].End);
                continue;
            }

            piece = piece.TrimEnd();
            b.Append(piece).Append(Glue(piece[^1], next.AsSpan().TrimStart()[0]));
            count++;
        }

        return (b.ToString(), count);
    }

    /// <summary>空の行で区切ったひと続き。</summary>
    /// <param name="Widest">いちばん長い行の幅。</param>
    /// <param name="Prose">最後が文の終わりの印で終わっている。</param>
    private readonly record struct Block(int Widest, bool Prose);

    private static bool Wrapped(string line, string next, Block block)
    {
        // 表やコードの字下げを崩さない
        if (Columns().IsMatch(line.Trim()) || Columns().IsMatch(next.Trim()))
        {
            return false;
        }

        if (Starts().IsMatch(next) || CodeStart().IsMatch(line) || Ends().IsMatch(line))
        {
            return false;
        }

        // 字下げが変わったら別の段落。箇条書きの2行目が、中身の頭にそろえてあるのは続き
        var indent = Indent(line);
        if (Indent(next) != indent && Indent(next) != Width(ListMark().Match(line).Value))
        {
            return false;
        }

        // パスやアドレスの並び
        if (IsOneWord(line) && IsOneWord(next))
        {
            return false;
        }

        // 英数字どうしは、コマンドや機器の設定の並びと見分けにくい。文として終わっていて、
        // 次の行の最初の単語が入りきらなかったときだけつなぐ
        if (Glue(line.TrimEnd()[^1], next.TrimStart()[0]) == " "
            && !(block.Prose && Width(line.TrimEnd()) + 1 + next.TrimStart().Split(' ')[0].Length > block.Widest))
        {
            return false;
        }

        // 読点で終わっていれば、短くても文の途中
        var width = Width(line.TrimEnd());
        return line.TrimEnd()[^1] is '、' or '，' || (width >= MinWidth && width >= block.Widest * Reach);
    }

    /// <summary>それぞれの行がどのひと続きに入っているかを、行ごとに持つ。</summary>
    private static Block[] Blocks(List<TextLines.Line> lines)
    {
        var blocks = new Block[lines.Count];
        for (var start = 0; start < lines.Count;)
        {
            var end = start;
            var max = 0;
            while (end < lines.Count && !string.IsNullOrWhiteSpace(lines[end].Body))
            {
                max = Math.Max(max, Width(lines[end].Body.TrimEnd()));
                end++;
            }

            var prose = end > start && lines[end - 1].Body.TrimEnd()[^1] is '.' or '!' or '?' or '。' or '！' or '？';
            Array.Fill(blocks, new Block(max, prose), start, end - start);
            start = end + 1;
        }

        return blocks;
    }

    /// <summary>英語の単語どうしの間にだけ、空白を入れる。</summary>
    private static string Glue(char before, char after) => IsWide(before) || IsWide(after) || before is '-' or '/' ? "" : " ";

    private static int Indent(string line) => Width(line[..^line.AsSpan().TrimStart().Length]);

    private static bool IsOneWord(string line) => line.Trim() is var t && t.All(c => c < 128 && c != ' ');

    private static int Width(string text) => text.Sum(c => char.IsLowSurrogate(c) ? 0 : IsWide(c) || char.IsHighSurrogate(c) ? 2 : 1);

    private static bool IsWide(char c) =>
        c is (>= '\u1100' and <= '\u115F') or (>= '\u2E80' and <= '\uA4CF') or (>= '\uAC00' and <= '\uD7A3')
            or (>= '\uF900' and <= '\uFAFF') or (>= '\uFE30' and <= '\uFE6F') or (>= '\uFF00' and <= '\uFF60') or (>= '\uFFE0' and <= '\uFFE6');

    /// <summary>タブや続いた空白で、列をそろえてある。英文の終わりに空白を2つ置く書き方は除く。</summary>
    [GeneratedRegex(@"\t|(?<![.!?])[ \u3000]{2}")]
    private static partial Regex Columns();

    /// <summary>箇条書きの印。</summary>
    [GeneratedRegex(@"^\s*(?:[-*+]\s+|[・•●○◦▪■□◆◇▶※→✓✔☑]\s*|[0-9０-９]{1,3}[.)．）](?=\s|[^\x00-\x7F])\s*|[①-⑳]\s*|[(（][0-9０-９]{1,3}[)）]\s*)")]
    private static partial Regex ListMark();

    /// <summary>新しい行の始まりだとわかる頭: 箇条書き、見出し、引用、表、ログの日付や時刻、コード。</summary>
    [GeneratedRegex(@"^\s*(?:[-*+]\s|[・•●○◦▪■□◆◇▶※→✓✔☑]|[0-9０-９]{1,3}[.)．）](?:\s|[^\x00-\x7F])|[①-⑳]|[(（][0-9０-９]{1,3}[)）]|[#>|$\[<【■{}]|//|/\*|```|\d{4}[-/]\d|\d{1,2}:\d\d|PS [A-Z]:)")]
    private static partial Regex Starts();

    [GeneratedRegex(@"^\s*(?:[#>|$\[<{}]|//|/\*|PS [A-Z]:|\d{4}[-/]\d{1,2}[-/]\d|\d{1,2}:\d\d:\d\d)")]
    private static partial Regex CodeStart();

    /// <summary>文かコードの1行が、ここで終わっている。</summary>
    [GeneratedRegex(@"(?:[。．！？!?.:：;；」』】{}()\[\]""'`\\|=>…]|です|ます|ました|でした|ません|ください|下さい)\s*$")]
    private static partial Regex Ends();
}
