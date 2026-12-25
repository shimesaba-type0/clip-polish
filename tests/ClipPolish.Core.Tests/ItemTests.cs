using System.Text;

namespace ClipPolish.Core.Tests;

public class ItemTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://example.com/a?b=c", ClipKind.Url)]
    [InlineData("  http://example.com \r\n", ClipKind.Url)]
    [InlineData("https://example.com を見て", ClipKind.Text)]
    [InlineData("example.com", ClipKind.Text)]
    [InlineData("https://", ClipKind.Text)]
    [InlineData("", ClipKind.Text)]
    public void 種類を見分ける(string text, ClipKind expected) =>
        Assert.Equal(expected, ClipItem.FromText(text, "", T0).Kind);

    [Fact]
    public void ファイルの見出しは名前だけ()
    {
        var i = ClipItem.FromFiles([@"C:\作業\一覧.xlsx", @"C:\作業\図面\", @"D:\"], "", T0);
        Assert.Equal(@"一覧.xlsx、図面、D:\", i.Label);
        Assert.Equal(3, i.FilePaths.Count);
    }

    [Fact]
    public void 見出しは空白をまとめて1行にする() =>
        Assert.Equal("a b c", ClipItem.FromText("  a\r\n\r\n b\t c ", "", T0).Label);

    [Fact]
    public void 長い見出しは絵文字の途中で切れない()
    {
        var label = ClipItem.FromText(new string('a', 199) + "😀", "", T0).Label;
        Assert.False(char.IsHighSurrogate(label[^1]));
    }

    [Fact]
    public void 種類が違えば同じ文字でも別のもの() =>
        Assert.NotEqual(ClipItem.FromText("a", "", T0).Hash, ClipItem.FromFiles(["a"], "", T0).Hash);

    [Theory]
    [InlineData("ＶＬＡＮ", true)]
    [InlineData("vlan 設定", true)]
    [InlineData("設定 スイッチ", true)]
    [InlineData("メモ", true)]
    [InlineData("ルーター", false)]
    [InlineData("", true)]
    public void 言葉をすべて含むものだけ見つかる(string query, bool found)
    {
        var item = ClipItem.FromText("スイッチの VLAN 設定", "メモ帳", T0);
        Assert.Equal(found, Search.Run([item], null, query).Count == 1);
    }

    [Fact]
    public void 種類で絞り_ピンを上に並べる()
    {
        var text = ClipItem.FromText("a", "", T0);
        var url = ClipItem.FromText("https://example.com", "", T0);
        var pin = ClipItem.FromText("b", "", T0);
        pin.Pinned = true;
        Assert.Equal([pin, text, url], Search.Run([text, url, pin], null, ""));
        Assert.Equal([url], Search.Run([text, url, pin], ClipKind.Url, ""));
    }

    [Theory]
    [InlineData("本社のスイッチ", "スイッチ", 3, 4)]
    [InlineData("Hello", "LL", 2, 2)]
    public void 一致した場所がわかる(string text, string query, int start, int length) =>
        Assert.Equal((start, length), Search.FirstHit(text, query));

    [Theory]
    [InlineData("ｶﾞｽ", "ガス")]
    [InlineData("abc", "")]
    [InlineData("abc", "z")]
    public void 位置がずれるときや一致しないときは印を付けない(string text, string query) =>
        Assert.Null(Search.FirstHit(text, query));

    [Fact]
    public void 長い文字は先頭だけを検索し_控えの分もメモリに数える()
    {
        var item = ClipItem.FromText("はじめ" + new string('x', 3_000_000) + "おわり", "", T0);
        Assert.Single(Search.Run([item], null, "はじめ"));
        Assert.Empty(Search.Run([item], null, "おわり"));
        Assert.True(item.SearchText.Length <= ClipItem.SearchLength + 100);
        Assert.Equal(3_000_006 * 2L + ClipItem.SearchLength * 2L, item.Bytes);
        Assert.Equal(12, ClipItem.FromText("abc", "", T0).Bytes);
    }

    [Fact]
    public void 壊れた文字でも検索は落ちない() =>
        Assert.Single(Search.Run([ClipItem.FromText("a\ud800b", "", T0)], null, "A"));

    [Fact]
    public void ピンは暗号化して保存し_読み戻せる()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "sub", "pins.dat");
        static byte[] Flip(byte[] b) => [.. b.Select(x => (byte)(x ^ 0x5A))];
        var file = new PinFile(path, Flip, Flip);
        Assert.Empty(file.Load().Pins);

        var pin = ClipItem.FromText("ひみつの定型文", "メモ帳", T0, html: [1, 2], rtf: [3]);
        pin.Pinned = true;
        var image = ClipItem.FromImage([9, 8, 7], [0, 0, 0, 0], 1, 1, "図", "ペイント", T0);
        image.Pinned = true;
        file.Save([pin, ClipItem.FromText("ただの履歴", "", T0), image]);

        Assert.DoesNotContain("ひみつの定型文", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        var (pins, broken) = file.Load();
        Assert.Null(broken);
        Assert.Equal(2, pins.Count);
        Assert.Equal((pin.Id, pin.Text, pin.Hash, true), (pins[0].Id, pins[0].Text, pins[0].Hash, pins[0].Pinned));
        Assert.Equal([1, 2], pins[0].Html);
        Assert.Equal([9, 8, 7], pins[1].Png);
    }

    [Fact]
    public void 読めないピンのファイルは消さずに退避する()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "pins.dat");
        File.WriteAllText(path, "壊れた中身");
        var (pins, broken) = new PinFile(path, b => b, b => b).Load();
        Assert.Empty(pins);
        Assert.False(File.Exists(path));
        Assert.Equal("壊れた中身", File.ReadAllText(broken!));
    }

    [Theory]
    [InlineData(0, "たった今")]
    [InlineData(59, "59分前")]
    [InlineData(60, "1時間前")]
    [InlineData(1440, "1日前")]
    public void どれくらい前か(int minutes, string expected) =>
        Assert.Equal(expected, Ago.Of(T0, T0.AddMinutes(minutes)));
}
