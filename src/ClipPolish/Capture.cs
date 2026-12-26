using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using ClipPolish.Core;

namespace ClipPolish;

/// <summary>設定で選んだアプリで画面を撮る。撮った画像がクリップボードに入れば、そのまま履歴に載る。</summary>
internal static class Capture
{
    /// <returns>始められなかったら、その理由。</returns>
    public static async Task<string?> StartAsync(Settings settings)
    {
        ProcessStartInfo start;
        if (settings.CaptureWith == CaptureApp.SnippingTool)
        {
            start = new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true };
        }
        else if (Problem(settings) is { } problem)
        {
            return problem;
        }
        else if (Command(settings) is { } command)
        {
            // シェルを通さず、選ばれた exe だけを直接起動する
            start = new ProcessStartInfo(command.Exe, command.Arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(command.Exe),
            };
        }
        else
        {
            return "撮影に使うアプリを起動できませんでした";
        }

        try
        {
            await KeepFlameshotRunning(start.FileName);
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return settings.CaptureWith switch
            {
                CaptureApp.SnippingTool => "Snipping Tool を開けませんでした",
                CaptureApp.Flameshot => "Flameshot を起動できませんでした",
                _ => $"{Path.GetFileName(start.FileName)} を起動できませんでした",
            };
        }
    }

    /// <summary>待っている間に済ませておけることをする。うまくいかなければ、撮るときに知らせる。</summary>
    public static async Task PrepareAsync(Settings settings)
    {
        try
        {
            if (settings.CaptureWith != CaptureApp.SnippingTool && Command(settings) is { } command)
            {
                await KeepFlameshotRunning(command.Exe);
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // 同じ失敗が、撮るときにも起きる
        }
    }

    /// <returns>選んだアプリが見つからないか、古くて呼べないなら、その知らせ。</returns>
    public static string? Problem(Settings settings)
    {
        if (settings.CaptureWith == CaptureApp.SnippingTool)
        {
            return null;
        }

        if (Command(settings) is { } command)
        {
            return TooOld(command);
        }

        return settings.CaptureWith == CaptureApp.Flameshot
            ? "Flameshot が見つかりません。flameshot.exe を選んでください"
            : "撮影に使うアプリの exe が見つかりません。選び直してください";
    }

    /// <returns>古くて呼べない Flameshot なら、その知らせ。</returns>
    public static string? TooOld(CaptureCommand command)
    {
        FileVersionInfo version;
        try
        {
            version = FileVersionInfo.GetVersionInfo(command.Exe);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 版がわからなければ、そのまま呼んでみる
            return null;
        }

        return command.IsTooOld(new Version(version.FileMajorPart, version.FileMinorPart))
            ? $"この Flameshot ({version.FileMajorPart}.{version.FileMinorPart}) は古く、撮った画像が履歴に載りません。{CaptureCommand.FirstFlameshot} 以降に更新してください"
            : null;
    }

    /// <summary>Snipping Tool 以外を選んだときに起動するもの。見つからなければ null。</summary>
    public static CaptureCommand? Command(Settings settings) =>
        CaptureCommand.For(settings, CaptureCommand.FlameshotPlaces(Environment.GetEnvironmentVariable).Concat(Running()), File.Exists);

    /// <summary>
    /// Flameshot は、トレイに常駐しているものがクリップボードに入れる。常駐がないときに撮ると、
    /// 画像がどこにも入らないまま終わる(15.0.0 で確認)ので、先に常駐させる。
    /// </summary>
    private static async Task KeepFlameshotRunning(string exe)
    {
        if (!Path.GetFileName(exe).Equals("flameshot.exe", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var running = Process.GetProcessesByName("flameshot");
        Array.ForEach(running, p => p.Dispose());
        if (running.Length > 0)
        {
            return;
        }

        using var resident = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
        if (resident is not null)
        {
            // 命令を受け取れるようになるまで待つ
            await Task.Run(() => resident.WaitForInputIdle(5000));
            await Task.Delay(500);
        }
    }

    /// <summary>インストールせずに使っている人のために、いま動いている Flameshot の場所も見る。</summary>
    private static IEnumerable<string> Running()
    {
        foreach (var process in Process.GetProcessesByName("flameshot"))
        {
            using (process)
            {
                string? path = null;
                try
                {
                    path = process.MainModule?.FileName;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    // 権限が違うか、見ている間に終わった
                }

                if (path is not null)
                {
                    yield return path;
                }
            }
        }
    }
}
