using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using ClipPolish.Core;

namespace ClipPolish;

/// <summary>設定で選んだアプリで画面を撮る。撮った画像がクリップボードに入れば、そのまま履歴に載る。</summary>
internal static class Capture
{
    /// <returns>始められなかったら、その理由。</returns>
    public static string? Start(Settings settings)
    {
        ProcessStartInfo start;
        if (settings.CaptureWith == CaptureApp.SnippingTool)
        {
            start = new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true };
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
            return settings.CaptureWith == CaptureApp.Flameshot
                ? "Flameshot が見つかりません。flameshot.exe を選んでください"
                : "撮影に使うアプリの exe が見つかりません。選び直してください";
        }

        try
        {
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

    /// <summary>Snipping Tool 以外を選んだときに起動するもの。見つからなければ null。</summary>
    public static CaptureCommand? Command(Settings settings) =>
        CaptureCommand.For(settings, CaptureCommand.FlameshotPlaces(Environment.GetEnvironmentVariable).Concat(Running()), File.Exists);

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
