namespace ClipPolish.Core;

/// <summary>文字を行に分ける。改行の種類(CRLF、LF、CR)は、行ごとにそのまま覚えておく。</summary>
public static class TextLines
{
    public readonly record struct Line(string Body, string End);

    /// <summary>最後が改行で終わるときは、その後ろに空の行が1つあると数える。</summary>
    public static List<Line> Split(string text)
    {
        var lines = new List<Line>();
        var start = 0;
        while (true)
        {
            var at = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (at < 0)
            {
                lines.Add(new Line(text[start..], ""));
                return lines;
            }

            at += start;
            var length = EndLength(text, at);
            lines.Add(new Line(text[start..at], text.Substring(at, length)));
            start = at + length;
        }
    }

    /// <summary>選んだ範囲にかかっている行の、最初と最後の番号。範囲が改行のすぐ後ろで終わるなら、次の行は数えない。</summary>
    public static (int First, int Last) Range(string text, int start, int length)
    {
        var end = start + length;
        if (length > 0 && text[end - 1] is '\r' or '\n')
        {
            end--;
        }

        return (IndexAt(text, start), IndexAt(text, end));
    }

    /// <summary>範囲にかかっている行の、頭から終わりまで。最後の改行は含まない。</summary>
    public static (int Start, int Length) Whole(string text, int start, int length)
    {
        var (first, last) = Range(text, start, length);
        var (from, at) = (0, 0);
        foreach (var (n, line) in Split(text).Index())
        {
            if (n == first)
            {
                from = at;
            }

            if (n == last)
            {
                return (from, at + line.Body.Length - from);
            }

            at += line.Body.Length + line.End.Length;
        }

        return (start, length);
    }

    private static int IndexAt(string text, int position)
    {
        var n = 0;
        for (var i = 0; i < position; i++)
        {
            if (text[i] is '\r' or '\n')
            {
                i += EndLength(text, i) - 1;
                n += i < position ? 1 : 0;
            }
        }

        return n;
    }

    private static int EndLength(string text, int at) => text[at] == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? 2 : 1;
}
