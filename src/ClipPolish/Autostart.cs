using Microsoft.Win32;

namespace ClipPolish;

/// <summary>ログオン時の自動起動。今のユーザーの設定だけを変える。</summary>
internal static class Autostart
{
    public const string BackgroundArgument = "--background";
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "clip-polish";

    private static string Command => $"\"{Environment.ProcessPath}\" {BackgroundArgument}";

    /// <summary>オンになっていて、今の exe の場所を指しているか。</summary>
    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (on)
        {
            key.SetValue(Name, Command);
        }
        else
        {
            key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
