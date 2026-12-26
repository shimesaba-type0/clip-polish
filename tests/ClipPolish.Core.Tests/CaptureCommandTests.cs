using ClipPolish.Core;

namespace ClipPolish.Core.Tests;

public class CaptureCommandTests
{
    // 部品のテストは Windows 以外でも走るので、その OS で絶対パスになる形にする
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\" : "/";
    private static readonly string A = Path.Combine(Root, "a", "flameshot.exe");
    private static readonly string B = Path.Combine(Root, "b", "flameshot.exe");

    [Fact]
    public void Flameshot_は最初に見つかった場所を使い_書いた引数で呼ぶ()
    {
        var s = new Settings { CaptureWith = CaptureApp.Flameshot };
        Assert.Equal(new CaptureCommand(B, "gui"), CaptureCommand.For(s, [A, B], p => p == B));
        s.FlameshotArguments = " gui --path \"C:\\my shots\" ";
        Assert.Equal(new CaptureCommand(B, "gui --path \"C:\\my shots\""), CaptureCommand.For(s, [A, B], p => p == B));
        s.FlameshotArguments = " ";
        Assert.Equal(new CaptureCommand(B, "gui"), CaptureCommand.For(s, [A, B], p => p == B));
        Assert.Null(CaptureCommand.For(s, [A, B], _ => false));
    }

    [Fact]
    public void 選んだ場所にないときは_別の_Flameshot_を使わない()
    {
        var s = new Settings { CaptureWith = CaptureApp.Flameshot, FlameshotPath = $"\"{A}\"" };
        Assert.Equal(A, CaptureCommand.For(s, [B], _ => true)!.Exe);
        Assert.Null(CaptureCommand.For(s, [B], p => p == B));
    }

    [Fact]
    public void その他は_書いたとおりの引数で呼ぶ()
    {
        var s = new Settings { CaptureWith = CaptureApp.Other, CapturePath = A, CaptureArguments = " --area \"x y\" " };
        Assert.Equal(new CaptureCommand(A, "--area \"x y\""), CaptureCommand.For(s, [B], _ => true));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Flameshot\bin\flameshot.exe", "gui --clipboard", "12.1", true)]
    [InlineData(@"C:\tools\Flameshot.EXE", "gui", "11.0", true)]
    [InlineData(@"C:\tools\flameshot.exe", "gui", "13.1", true)]
    [InlineData(@"C:\tools\flameshot.exe", "gui", "13.2", false)]
    [InlineData(@"C:\tools\flameshot.exe", "gui", "15.0", false)]
    [InlineData(@"C:\tools\flameshot.exe", "gui", "0.0", false)]
    [InlineData(@"C:\tools\flameshot.exe", "", "12.1", false)]
    [InlineData(@"C:\flameshot\other.exe", "gui", "12.1", false)]
    public void 古い_Flameshot_に気づく(string exe, string arguments, string version, bool expected) =>
        Assert.Equal(expected, new CaptureCommand(exe, arguments).IsTooOld(new Version(version)));

    [Theory]
    [InlineData("")]
    [InlineData("flameshot.exe")]
    [InlineData("/a/run.bat")]
    public void 場所のはっきりした_exe_だけを呼ぶ(string path)
    {
        var s = new Settings { CaptureWith = CaptureApp.Other, CapturePath = path };
        Assert.Null(CaptureCommand.For(s, [B], _ => true));
    }

    [Fact]
    public void ふつう入っている場所と_PATH_を探す()
    {
        var env = new Dictionary<string, string> { ["ProgramFiles"] = "PF", ["USERPROFILE"] = "HOME", ["PATH"] = "x;\"y z\";;" };
        var places = CaptureCommand.FlameshotPlaces(env.GetValueOrDefault).ToList();
        Assert.Equal(Path.Combine("PF", "Flameshot", "bin", "flameshot.exe"), places[0]);
        Assert.Contains(Path.Combine("HOME", "scoop", "apps", "flameshot", "current", "bin", "flameshot.exe"), places);
        Assert.Equal([Path.Combine("x", "flameshot.exe"), Path.Combine("y z", "flameshot.exe")], places[^2..]);
    }

    [Fact]
    public void 撮影の設定が残り_おかしな値は既定に戻る()
    {
        var s = new Settings { CaptureWith = CaptureApp.Other, CapturePath = A, CaptureArguments = "gui", FlameshotArguments = "gui --clipboard" };
        var again = Settings.Parse(s.ToJson());
        Assert.Equal((CaptureApp.Other, A, "gui"), (again.CaptureWith, again.CapturePath, again.CaptureArguments));
        Assert.Equal("gui --clipboard", again.FlameshotArguments);
        var broken = Settings.Parse("""{ "CaptureWith": 9, "FlameshotArguments": null, "FlameshotPath": null, "CapturePath": null, "CaptureArguments": null }""");
        Assert.Equal((CaptureApp.SnippingTool, "", "", ""), (broken.CaptureWith, broken.FlameshotPath, broken.CapturePath, broken.CaptureArguments));
        Assert.Equal("gui", broken.FlameshotArguments);
    }
}
