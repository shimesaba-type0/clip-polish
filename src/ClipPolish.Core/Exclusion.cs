namespace ClipPolish.Core;

/// <summary>履歴に残さないコピーを見分ける。</summary>
public static class Exclusion
{
    public const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
    public const string ViewerIgnoreFormat = "Clipboard Viewer Ignore";
    public const string CanIncludeFormat = "CanIncludeInClipboardHistory";

    public static readonly string[] PasswordManagers =
    [
        "KeePassXC", "KeePass", "1Password", "Bitwarden", "LastPass", "Dashlane",
        "KeeperPasswordManager", "NordPass", "ProtonPass", "Enpass", "RoboForm",
    ];

    /// <param name="hasFormat">その名前の形式がクリップボードにあるか。</param>
    /// <param name="readDword">その形式の中身を数として読む。読めなければ null で、念のため残さないほうに倒す。</param>
    public static bool ByFormat(Func<string, bool> hasFormat, Func<string, uint?> readDword) =>
        hasFormat(ExcludeFormat)
        || hasFormat(ViewerIgnoreFormat)
        || (hasFormat(CanIncludeFormat) && readDword(CanIncludeFormat) is null or 0);

    public static bool ByApp(IEnumerable<string?> processNames, IEnumerable<string> excluded)
    {
        var set = excluded.Select(Key).Where(k => k.Length > 0).ToHashSet();
        return processNames.Any(p => p is not null && set.Contains(Key(p)));
    }

    private static string Key(string name)
    {
        var n = name.Trim().ToLowerInvariant();
        if (n.EndsWith(".exe", StringComparison.Ordinal))
        {
            n = n[..^4];
        }

        return n.Replace(" ", "");
    }
}
