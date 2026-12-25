using System.Diagnostics;
using System.IO;

namespace ClipPolish.Win32;

/// <summary>コピー元のアプリ。</summary>
internal sealed record SourceApp(string? Process, string Name)
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SnippingTool"] = "Snipping Tool",
        ["ScreenClippingHost"] = "Snipping Tool",
        ["explorer"] = "エクスプローラー",
        ["flameshot"] = "Flameshot",
        ["clip-polish"] = "clip polish",
    };

    private static readonly Dictionary<string, SourceApp> Cache = new(StringComparer.OrdinalIgnoreCase);

    public bool TakesScreenshots => Name is "Snipping Tool" or "Flameshot";

    public static SourceApp Of(IntPtr hwnd)
    {
        if (Native.PathOf(Native.PidOf(hwnd)) is not { } path)
        {
            return new SourceApp(null, "");
        }

        if (Cache.TryGetValue(path, out var hit))
        {
            return hit;
        }

        var process = Path.GetFileNameWithoutExtension(path);
        return Cache[path] = new SourceApp(process, Known.GetValueOrDefault(process) ?? Description(path) ?? process);
    }

    private static string? Description(string path)
    {
        try
        {
            var d = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            return string.IsNullOrEmpty(d) ? null : d;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
