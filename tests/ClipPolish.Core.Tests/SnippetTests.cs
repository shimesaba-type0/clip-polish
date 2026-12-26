namespace ClipPolish.Core.Tests;

public class SnippetTests
{
    private const string Report = "{{宛名}} 様\n\n{{場所:本社}}の作業が {{今日}} {{時刻}} に完了しました。\n{{場所}}の担当は {{担当}} です。";
    private static readonly DateTime Now = new(2026, 12, 25, 9, 5, 0);
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void 聞く欄は出てくる順に1回ずつ()
    {
        Assert.Equal(["宛名=", "場所=本社", "担当="], Snippet.Fields(Report).Select(f => $"{f.Name}={f.Default}"));
        Assert.Equal(["場所=支店"], Snippet.Fields("{{場所}} {{場所:支店}} {{ 場所 : 倉庫}}").Select(f => $"{f.Name}={f.Default}"));
    }

    [Fact]
    public void 埋めた文になる()
    {
        var values = new Dictionary<string, string> { ["宛名"] = "見本商事", ["場所"] = "支店", ["担当"] = "{{宛名}}" };
        Assert.Equal("見本商事 様\n\n支店の作業が 12月25日(金) 9:05 に完了しました。\n支店の担当は {{宛名}} です。", Snippet.Fill(Report, values, Now));
        Assert.Equal(" 様", Snippet.Fill("{{宛名}} 様", new Dictionary<string, string>(), Now));
    }

    [Theory]
    [InlineData("{{宛名}}", true)]
    [InlineData("{{今日}}", true)]
    [InlineData("{{場所：本社}}", true)]
    [InlineData("{{}}", false)]
    [InlineData("{{ }}", false)]
    [InlineData("{{:本社}}", false)]
    [InlineData("{宛名}", false)]
    [InlineData("{{宛\n名}}", false)]
    [InlineData("{{", false)]
    public void 変数かどうか(string text, bool expected)
    {
        Assert.Equal(expected, Snippet.HasVariables(text));
        if (!expected)
        {
            Assert.Equal(text, Snippet.Fill(text, new Dictionary<string, string>(), Now));
        }
    }

    [Theory]
    [InlineData("{{a}} {{宛名}}", "{{a}}", true)]
    [InlineData("{{宛名}}", "{{a}}", true)]
    [InlineData("{{a}} {{a}}", "{{a}}", true)]
    [InlineData("- {{a}}", "{{a}} {{b}}", false)]
    [InlineData("{{ }}", "", false)]
    public void 書き足した変数に気づく(string text, string original, bool expected) => Assert.Equal(expected, Snippet.Adds(text, original));

    [Theory]
    [InlineData("を {{ 場所:本社 }} で", 5, 2, 5, 2)]
    [InlineData("を {{ 場所:本社 }} で", 9, 0, 5, 2)]
    [InlineData("を {{ 場所:本社 }} で", 0, 2, -1, 0)]
    [InlineData("を {{ 場所:本社 }} で", 2, 0, -1, 0)]
    [InlineData("{{}}", 2, 0, -1, 0)]
    public void すでにある変数の名前を見つける(string text, int start, int length, int from, int size)
    {
        (int, int)? expected = from < 0 ? null : (from, size);
        Assert.Equal(expected, Snippet.NameAt(text, start, length));
    }

    [Fact]
    public void かっこだけが並ぶ長い文でもすぐ終わる()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(Snippet.HasVariables(string.Concat(Enumerable.Repeat("{{ ", 300_000))));
        Assert.False(Snippet.HasVariables("{{" + new string(' ', 900_000)));
        Assert.True(clock.ElapsedMilliseconds < 3000, $"{clock.ElapsedMilliseconds} ミリ秒");
    }

    [Theory]
    [InlineData(Report, "宛名 様")]
    [InlineData("\n  {{場所:本社}}の点検 {{今日}}  \n次", "本社の点検 今日")]
    [InlineData("一二三四五六七八九十一二三四五六七八九十一二三四五六", "一二三四五六七八九十一二三四五六七八九十一二三四")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaa😀", "aaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData(" \n", "")]
    public void 見出しは最初の行から作る(string text, string expected) => Assert.Equal(expected, Snippet.TitleOf(text));

    [Fact]
    public void 新しい変数の名前は重ならない()
    {
        Assert.Equal("変数1", Snippet.NewName("本社"));
        Assert.Equal("変数3", Snippet.NewName("{{変数1:a}} {{変数2}}"));
    }

    [Fact]
    public void 変数を埋めるのはピンだけ()
    {
        var copied = ClipItem.FromText("hosts: {{ inventory }}", "", T0);
        Assert.False(copied.IsTemplate);
        copied.Pinned = true;
        Assert.True(copied.IsTemplate);
        Assert.False(ClipItem.FromSnippet("変数なし", T0).IsTemplate);
    }

    [Fact]
    public void 定型文は_同じ内容の履歴を残したまま_ピンに増える()
    {
        var h = new History();
        var pins = 0;
        h.PinsChanged += () => pins++;
        h.Add(ClipItem.FromText("a", "", T0));
        h.AddPin(ClipItem.FromSnippet("a", T0));
        Assert.Equal([true, false], h.Items.Select(i => i.Pinned));
        Assert.Equal(1, pins);
    }

    [Fact]
    public void 上書きしても場所とIdは変わらず_元に戻せる()
    {
        var h = new History();
        h.AddPin(ClipItem.FromSnippet("一つ目", T0));
        var middle = ClipItem.FromSnippet("二つ目", T0);
        h.AddPin(middle);
        h.AddPin(ClipItem.FromSnippet("三つ目", T0));
        var pins = 0;
        h.PinsChanged += () => pins++;
        Assert.True(h.Replace(ClipItem.FromSnippet("{{宛名}} 様", T0.AddDays(1), middle)));
        Assert.Equal(["三つ目", "{{宛名}} 様", "一つ目"], h.Items.Select(i => i.Text));
        Assert.Equal((middle.Id, T0, "宛名 様", true), (h.Items[1].Id, h.Items[1].At, h.Items[1].Title, h.Items[1].Pinned));
        Assert.True(h.Replace(middle));
        Assert.Same(middle, h.Items[1]);
        Assert.Equal(2, pins);
        h.Remove(middle);
        Assert.False(h.Replace(middle));
    }

    [Fact]
    public void ピンのファイルに残り_読み戻せる()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "pins.dat");
        byte[] Flip(byte[] data) => [.. data.Select(b => (byte)~b)];
        new PinFile(path, Flip, Flip).Save([ClipItem.FromSnippet(Report, T0)]);
        var pin = Assert.Single(new PinFile(path, Flip, Flip).Load().Pins);
        Assert.Equal((Report, "宛名 様", "定型文"), (pin.Text, pin.Title, pin.App));
        Assert.True(pin.IsTemplate);
    }
}
