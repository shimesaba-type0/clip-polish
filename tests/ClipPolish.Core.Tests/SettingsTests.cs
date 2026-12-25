namespace ClipPolish.Core.Tests;

public class SettingsTests
{
    [Theory]
    [InlineData("Ctrl+Alt+V", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x56)]
    [InlineData("shift + ctrl + 7", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x37)]
    [InlineData("F12", HotkeyModifiers.None, 0x7B)]
    [InlineData("PrtSc", HotkeyModifiers.None, 0x2C)]
    [InlineData("Win+Space", HotkeyModifiers.Win, 0x20)]
    public void ホットキーを読める(string text, HotkeyModifiers mods, int vk)
    {
        Assert.True(Hotkey.TryParse(text, out var key));
        Assert.Equal(new Hotkey(mods, vk), key);
        Assert.True(Hotkey.TryParse(key.ToString(), out var again));
        Assert.Equal(key, again);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("V")]
    [InlineData("Shift+V")]
    [InlineData("Ctrl+V")]
    [InlineData("Alt+Left")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+F25")]
    [InlineData("3+V")]
    [InlineData("None+V")]
    [InlineData("Hyper+V")]
    public void 使えないホットキーは断る(string? text) => Assert.False(Hotkey.TryParse(text, out _));

    [Fact]
    public void 設定は書いて読み戻せる()
    {
        var s = new Settings { Keep = KeepFor.FourHours, Look = Look.Dark, Glass = 80, ClearOnLock = true, ExcludedApps = ["秘密"] };
        var json = s.ToJson();
        Assert.Contains("秘密", json);
        var r = Settings.Parse(json);
        Assert.Equal((KeepFor.FourHours, Look.Dark, 80, true), (r.Keep, r.Look, r.Glass, r.ClearOnLock));
        Assert.Equal(["秘密"], r.ExcludedApps);
    }

    [Fact]
    public void おかしな値は既定に戻る()
    {
        var s = Settings.Parse("""{ "Glass": 999, "OpenKey": "V", "CaptureDelaySeconds": 0, "Keep": 42, "ExcludedApps": null }""");
        Assert.Equal(Settings.GlassMax, s.Glass);
        Assert.Equal("Ctrl+Alt+V", s.OpenKey);
        Assert.Equal(1, s.CaptureDelaySeconds);
        Assert.Equal(30, Settings.Parse("""{ "CaptureDelaySeconds": 99 }""").CaptureDelaySeconds);
        Assert.Equal(KeepFor.UntilPowerOff, s.Keep);
        Assert.Contains("KeePassXC", s.ExcludedApps);
    }

    [Theory]
    [InlineData("KeePassXC", true)]
    [InlineData("keepassxc.exe", true)]
    [InlineData("Proton Pass", true)]
    [InlineData("notepad", false)]
    [InlineData(null, false)]
    public void パスワード管理アプリを除く(string? process, bool excluded) =>
        Assert.Equal(excluded, Exclusion.ByApp([null, process], new Settings().ExcludedApps));

    [Theory]
    [InlineData(Exclusion.ExcludeFormat, null, true)]
    [InlineData(Exclusion.ViewerIgnoreFormat, null, true)]
    [InlineData(Exclusion.CanIncludeFormat, 0u, true)]
    [InlineData(Exclusion.CanIncludeFormat, 1u, false)]
    [InlineData(Exclusion.CanIncludeFormat, null, true)]
    [InlineData("HTML Format", null, false)]
    public void 残すなという印を守る(string format, uint? value, bool excluded) =>
        Assert.Equal(excluded, Exclusion.ByFormat(f => f == format, _ => value));

    [Fact]
    public void ソースは通信の部品を使わない()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "ClipPolish.slnx")))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        var bad = Directory.EnumerateFiles(Path.Combine(dir, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj"))
            .Where(f => File.ReadAllText(f) is var t && (t.Contains("System.Net") || t.Contains("HttpClient") || t.Contains("ws2_32") || t.Contains("winhttp") || t.Contains("wininet")));
        Assert.Empty(bad);
    }

    [Fact]
    public void 手で変えた大きさが残り_おかしな大きさは捨てる()
    {
        var s = new Settings();
        s.Sizes["Pick"] = new PanelSize(520, 700);
        s.Sizes["Crop"] = new PanelSize(0, 700);
        var again = Settings.Parse(s.ToJson());
        Assert.Equal(new PanelSize(520, 700), again.Sizes["Pick"]);
        Assert.False(again.Sizes.ContainsKey("Crop"));
        Assert.Empty(Settings.Parse("""{ "Sizes": null }""").Sizes);
        Assert.Empty(Settings.Parse("""{ "Sizes": { "Pick": null } }""").Sizes);
    }
}
