namespace ClipPolish.Core.Tests;

public class HistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static ClipItem Text(string text, int minute = 0) => ClipItem.FromText(text, "メモ帳", T0.AddMinutes(minute));

    private static string[] Texts(History h) => [.. h.Items.Select(i => i.Text)];

    [Fact]
    public void 新しいものが先頭に来る()
    {
        var h = new History();
        h.Add(Text("a"));
        h.Add(Text("b", 1));
        Assert.Equal(["b", "a"], Texts(h));
    }

    [Fact]
    public void 同じ内容は1件にまとめて先頭に寄せる()
    {
        var h = new History();
        h.Add(Text("a"));
        h.Add(Text("b", 1));
        h.Add(Text("a", 2));
        Assert.Equal(["a", "b"], Texts(h));
        Assert.Equal(T0.AddMinutes(2), h.Items[0].At);
    }

    [Fact]
    public void ピンと同じものをコピーしても履歴の先頭に出て_ピンも残る()
    {
        var h = new History();
        h.SetPinned(h.Add(Text("a")), true);
        h.Add(Text("b", 1));
        h.Add(Text("a", 2));
        Assert.Equal(["a", "b", "a"], Texts(h));
        Assert.Equal([false, false, true], h.Items.Select(i => i.Pinned));
    }

    [Fact]
    public void ピンを外すと同じ内容の履歴とまとまる()
    {
        var h = new History();
        var pin = h.Add(Text("a"));
        h.SetPinned(pin, true);
        h.Add(Text("a", 1));
        h.SetPinned(pin, false);
        Assert.Same(pin, Assert.Single(h.Items));
    }

    [Fact]
    public void 古いピンを外してもすぐには消えない()
    {
        var h = new History();
        var pin = h.Add(Text("a"));
        h.SetPinned(pin, true);
        h.Add(Text("b", 200));
        h.SetPinned(pin, false, T0.AddMinutes(300));
        Assert.Equal(["a", "b"], Texts(h));
        h.Expire(T0.AddMinutes(301), KeepFor.TwoHours);
        Assert.Equal(["a", "b"], Texts(h));
        h.Expire(T0.AddMinutes(420), KeepFor.TwoHours);
        Assert.Empty(h.Items);
    }

    [Fact]
    public void 件数の上限を超えると古いものから消え_ピンは数えない()
    {
        var h = new History(maxItems: 2);
        h.SetPinned(h.Add(Text("pin")), true);
        h.Add(Text("a", 1));
        h.Add(Text("b", 2));
        h.Add(Text("c", 3));
        Assert.Equal(["c", "b", "pin"], Texts(h));
    }

    [Fact]
    public void 大きさの上限を超えても最新の1件は残る()
    {
        var h = new History(maxBytes: 10);
        h.Add(Text("aaa"));
        h.Add(Text(new string('b', 100), 1));
        Assert.Equal(new string('b', 100), Assert.Single(h.Items).Text);
    }

    [Fact]
    public void 消したものは元の場所に戻せる()
    {
        var h = new History();
        h.Add(Text("a"));
        var b = h.Add(Text("b", 1));
        h.Add(Text("c", 2));
        var undo = h.Remove(b);
        Assert.Equal(["c", "a"], Texts(h));
        h.Add(Text("d", 3));
        undo();
        Assert.Equal(["d", "c", "b", "a"], Texts(h));
        undo();
        Assert.Equal(4, h.Items.Count);
    }

    [Fact]
    public void 消した後に同じものをコピーしていたら_戻しても増えない()
    {
        var h = new History();
        var undo = h.Remove(h.Add(Text("a")));
        h.Add(Text("a", 1));
        undo();
        Assert.Single(h.Items);
    }

    [Fact]
    public void すべて消してもピンは残り_元に戻せる()
    {
        var h = new History();
        h.Add(Text("a"));
        h.SetPinned(h.Add(Text("pin", 1)), true);
        h.Add(Text("b", 2));
        var (count, undo) = h.ClearUnpinned();
        Assert.Equal(2, count);
        Assert.Equal(["pin"], Texts(h));
        undo();
        Assert.Equal(["a", "b", "pin"], Texts(h).Order());
        Assert.Equal(["b", "a"], h.Items.Where(i => !i.Pinned).Select(i => i.Text));
    }

    [Theory]
    [InlineData(KeepFor.UntilPowerOff, 100, 0)]
    [InlineData(KeepFor.TwoHours, 119, 0)]
    [InlineData(KeepFor.TwoHours, 120, 1)]
    [InlineData(KeepFor.FourHours, 240, 1)]
    [InlineData(KeepFor.EightHours, 479, 0)]
    [InlineData(KeepFor.EightHours, 480, 1)]
    public void 残す長さを過ぎたら消える(KeepFor keep, int minutes, int expected)
    {
        var h = new History();
        h.SetPinned(h.Add(Text("pin")), true);
        h.Add(Text("a"));
        Assert.Equal(expected, h.Expire(T0.AddMinutes(minutes), keep));
        Assert.Contains("pin", Texts(h));
    }

    [Fact]
    public void ピンの知らせはピンが変わったときだけ出る()
    {
        var h = new History();
        var n = 0;
        h.PinsChanged += () => n++;
        var a = h.Add(Text("a"));
        h.Remove(h.Add(Text("b", 1)))();
        Assert.Equal(0, n);
        h.SetPinned(a, true);
        Assert.Equal(1, n);
        var undo = h.Remove(a);
        Assert.Equal(2, n);
        undo();
        Assert.Equal(3, n);
    }
}
