namespace ClipPolish.Core.Tests;

public class LineTests
{
    private const string Places = "本社-3階\n本社-4階\n支店-1階\n支店-2階\n倉庫";

    [Theory]
    [InlineData("%n", 1, "1")]
    [InlineData("{n}", 1, "1")]
    [InlineData("%02d", 1, "01")]
    [InlineData("%3d", 1, "  1")]
    [InlineData("%d", 1, "1")]
    [InlineData("%3n", 1, "001")]
    [InlineData("%3n", 1234, "1234")]
    [InlineData("%3n", -5, "-05")]
    [InlineData("%3d", -5, " -5")]
    [InlineData("%03d", -5, "-05")]
    [InlineData("%99n", 1, "000000000001")]
    [InlineData("100%%n", 1, "100%n")]
    [InlineData("50% ", 1, "50% ")]
    [InlineData("%", 1, "%")]
    [InlineData("%3", 1, "%3")]
    [InlineData("%n/%n", 7, "7/7")]
    public void 番号の書き方(string mark, long n, string expected) => Assert.Equal(expected, LineMarks.Fill(mark, n));

    [Theory]
    [InlineData("%n. ", true)]
    [InlineData("{n}", true)]
    [InlineData("%%n", false)]
    [InlineData("50% ", false)]
    [InlineData("", false)]
    public void 番号があるかを見分ける(string mark, bool expected) => Assert.Equal(expected, LineMarks.HasNumber(mark));

    [Fact]
    public void 各行の頭と末尾に足す()
    {
        var (text, count) = LineMarks.Apply(Places, "・", ";");
        Assert.Equal("・本社-3階;\n・本社-4階;\n・支店-1階;\n・支店-2階;\n・倉庫;", text);
        Assert.Equal(5, count);
    }

    [Theory]
    [InlineData(98, 1, "98 100 102")]
    [InlineData(2, 2, "2 6 10")]
    [InlineData(5, -1, "5 3 1")]
    [InlineData(1, -1, "1 -1 -3")]
    public void 番号の始まりと増え方(long start, long step, string expected)
    {
        var lines = LineMarks.Apply(Places, "%n ", "", start, step).Text.Split('\n');
        Assert.Equal(expected, string.Join(' ', new[] { lines[0], lines[2], lines[4] }.Select(l => l.Split(' ')[0])));
    }

    [Fact]
    public void 空の行には足さず_番号も進めない_改行の種類も変えない()
    {
        var (text, count) = LineMarks.Apply("a\r\n\r\n  \nb\n", "%n:", "");
        Assert.Equal("1:a\r\n\r\n  \n2:b\n", text);
        Assert.Equal(2, count);
    }

    [Fact]
    public void 選んだ行だけに足す()
    {
        var (first, last) = TextLines.Range(Places, 8, 8);
        Assert.Equal((1, 2), (first, last));
        Assert.Equal("本社-3階\n1. 本社-4階\n2. 支店-1階\n支店-2階\n倉庫", LineMarks.Apply(Places, "%n. ", "", first: first, last: last).Text);
    }

    [Theory]
    [InlineData("a\r\nb\r\nc", 0, 3, 0, 0)]
    [InlineData("a\r\nb\r\nc", 0, 4, 0, 1)]
    [InlineData("a\r\nb\r\nc", 3, 1, 1, 1)]
    [InlineData("a\r\nb\r\nc", 0, 6, 0, 1)]
    [InlineData("a\nb\nc", 2, 3, 1, 2)]
    [InlineData("a\n\nb", 0, 2, 0, 0)]
    public void 範囲にかかる行(string text, int start, int length, int first, int last) =>
        Assert.Equal((first, last), TextLines.Range(text, start, length));

    [Theory]
    [InlineData("ab\r\ncd\r\nef", 1, 5, 0, 6)]
    [InlineData("ab\r\ncd\r\nef", 2, 1, 0, 2)]
    [InlineData("ab\r\ncd\r\nef", 4, 4, 4, 2)]
    [InlineData("ab\ncd\nef", 4, 3, 3, 5)]
    public void 範囲を行の頭と終わりまで広げる(string text, int start, int length, int from, int size) =>
        Assert.Equal((from, size), TextLines.Whole(text, start, length));

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("a\n")]
    [InlineData("\r\na\r\r\n\nb")]
    public void 分けた行を並べると元に戻る(string text) =>
        Assert.Equal(text, string.Concat(TextLines.Split(text).Select(l => l.Body + l.End)));

    [Theory]

    // 折り返された文
    [InlineData("本日の作業は予定どおりに進み、夕方までにすべて終わる見込みが出ま\nした。明日は朝から確認します。",
        "本日の作業は予定どおりに進み、夕方までにすべて終わる見込みが出ました。明日は朝から確認します。", 1)]
    [InlineData("The quick brown fox jumps over the lazy\r\ndog and runs away from the noisy little\r\ntown.",
        "The quick brown fox jumps over the lazy dog and runs away from the noisy little town.", 2)]
    [InlineData("設定を変えたあとは、\n必ず再起動してください。", "設定を変えたあとは、必ず再起動してください。", 1)]

    // 日本語と英語の境目には空白を入れない
    [InlineData("スイッチの設定を変えるときは、先に今の VLAN\nの一覧を控えておくと、あとで戻しやすくなります。",
        "スイッチの設定を変えるときは、先に今の VLANの一覧を控えておくと、あとで戻しやすくなります。", 1)]

    // 画面の写しで、全部の行が同じだけ下がっている
    [InlineData("  この設定は再起動しなくても有効になりますが、念のため確認し\n  てから次に進みます。",
        "  この設定は再起動しなくても有効になりますが、念のため確認してから次に進みます。", 1)]

    // 段落の頭だけ下がっている。空の行の先とはつながない
    [InlineData("　本日は朝から雨が降り続いたため、予定していた屋外での作業\nを中止しました。\n\n次は金曜日の予定です。",
        "　本日は朝から雨が降り続いたため、予定していた屋外での作業を中止しました。\n\n次は金曜日の予定です。", 1)]

    // 箇条書きの1項目が折り返されている
    [InlineData("- 支店のルーターを新しいものに入れ替えて、設定を元の機器から移\n  す\n- 倉庫の無線を確かめる",
        "- 支店のルーターを新しいものに入れ替えて、設定を元の機器から移す\n- 倉庫の無線を確かめる", 1)]
    public void 文の途中の改行をつなぐ(string text, string expected, int count) => Assert.Equal((expected, count), LineJoin.Run(text));

    [Theory]
    [InlineData(Places)]
    [InlineData("お疲れさまです\n本日の会議は中止になりました\nよろしくお願いします")]
    [InlineData("1. 支店のルーターを新しいものに入れ替えて設定を移す\n2. 倉庫の無線を新しいものに入れ替えて設定を移す作業")]
    [InlineData("・支店のルーターを新しいものに入れ替えて設定を移す\n・倉庫の無線を新しいものに入れ替えて設定を移す作業")]
    [InlineData("2026-12-25 10:00:00 ERROR link down on port 12\n2026-12-25 10:00:05 ERROR link down on port 13")]
    [InlineData("[INFO] service started on the main host now\n[INFO] service started on the backup host now")]
    [InlineData("sudo systemctl restart nginx\nsudo systemctl status nginx.service")]
    [InlineData(" switchport trunk allowed vlan 10,20\n switchport mode trunk")]
    [InlineData(" description uplink to core switch\n switchport mode access")]
    [InlineData("git fetch origin main --prune --tags\ncd ./work\nmake test")]
    [InlineData("var first = Compute(alpha, beta, gamma);\nvar second = Compute(alpha, beta, delta);")]
    [InlineData("if (value is not null && value.Length > 0) {\n    Console.WriteLine(value.Trim().ToLower())\n}")]
    [InlineData("https://example.com/docs/switch/vlan/settings\nhttps://example.com/docs/router/route/settings")]
    [InlineData("本社-コアSW\t192.0.2.1\t48 / 48\t正常に動いています\n本社-2階SW\t192.0.2.12\t31 / 48\t正常に動いています")]
    [InlineData("名前                アドレス            状態\nルーター            192.0.2.1           正常")]
    [InlineData("```\nこの中はコードなので、長い行が続いていても触らないようにしておく\nこの中はコードなので、長い行が続いていても触らないようにしておく\n```")]
    [InlineData("> 前のメールで、入れ替えの日程について次のように書かれていました\n> 十二月の終わりまでに済ませる")]
    [InlineData("本日の作業は予定どおりに進み、夕方までにすべて終わりました。\n明日は朝から確認します。")]
    [InlineData("次のものを忘れずに持ってきてくださるようお願いいたします:\n筆記用具")]
    [InlineData("")]
    [InlineData("\n\n")]
    public void 箇条書きや表やコードは残す(string text) => Assert.Equal((text, 0), LineJoin.Run(text));

    [Fact]
    public void 行を選んだときは_見分けずに空の行のほかをつなぐ()
    {
        Assert.Equal(("本社-3階本社-4階支店-1階支店-2階倉庫", 4), LineJoin.Run(Places, all: true));
        Assert.Equal(("a b\r\n\r\nc d", 2), LineJoin.Run("a\r\nb\r\n\r\nc\r\n  d", all: true));
        Assert.Equal(("a\n", 0), LineJoin.Run("a\n", all: true));
    }
}
