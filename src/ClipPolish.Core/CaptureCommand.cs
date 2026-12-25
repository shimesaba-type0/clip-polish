namespace ClipPolish.Core;

public enum CaptureApp
{
    SnippingTool,
    Flameshot,
    Other,
}

/// <summary>画面を撮るときに起動する exe と引数。</summary>
public sealed record CaptureCommand(string Exe, string Arguments)
{
    /// <summary>範囲を選ぶ画面を出し、確定したらクリップボードに入れる。クリップボードに入れば履歴に載る。</summary>
    public const string FlameshotArguments = "gui --clipboard";

    /// <summary>設定から組み立てる。exe が見つからなければ null。Snipping Tool は exe で呼ばないので、ここでは扱わない。</summary>
    /// <param name="places">Flameshot を探す場所。前にあるものを先に使う。</param>
    public static CaptureCommand? For(Settings settings, IEnumerable<string> places, Func<string, bool> exists)
    {
        if (settings.CaptureWith == CaptureApp.Other)
        {
            var exe = Clean(settings.CapturePath);
            return Usable(exe) ? new CaptureCommand(exe, settings.CaptureArguments.Trim()) : null;
        }

        // 自分で選んだ場所があれば、見つからなくても勝手に別のものは使わない
        var chosen = Clean(settings.FlameshotPath);
        var found = chosen.Length > 0 ? (Usable(chosen) ? chosen : null) : places.FirstOrDefault(Usable);
        return found is null ? null : new CaptureCommand(found, FlameshotArguments);

        bool Usable(string path) => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(path) && exists(path);
    }

    /// <summary>エクスプローラーの「パスのコピー」で付く引用符を外し、%変数% を開く。</summary>
    public static string Clean(string path) => Environment.ExpandEnvironmentVariables(path.Trim().Trim('"').Trim());

    /// <summary>Flameshot がふつう入っている場所。</summary>
    public static IEnumerable<string> FlameshotPlaces(Func<string, string?> variable)
    {
        foreach (var root in new[] { "ProgramFiles", "ProgramW6432", "ProgramFiles(x86)" })
        {
            if (variable(root) is { Length: > 0 } folder)
            {
                yield return Path.Combine(folder, "Flameshot", "bin", "flameshot.exe");
            }
        }

        if (variable("USERPROFILE") is { Length: > 0 } home)
        {
            var scoop = Path.Combine(home, "scoop", "apps", "flameshot", "current");
            yield return Path.Combine(scoop, "bin", "flameshot.exe");
            yield return Path.Combine(scoop, "flameshot.exe");
        }

        foreach (var folder in (variable("PATH") ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            yield return Path.Combine(folder.Trim('"'), "flameshot.exe");
        }
    }
}
