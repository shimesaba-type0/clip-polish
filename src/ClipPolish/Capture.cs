using System.ComponentModel;
using System.Diagnostics;

namespace ClipPolish;

/// <summary>Windows の Snipping Tool で撮る。撮った画像はクリップボードに入るので、そのまま履歴に載る。</summary>
internal static class Capture
{
    /// <returns>始められなかったら false。</returns>
    public static bool Start()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
