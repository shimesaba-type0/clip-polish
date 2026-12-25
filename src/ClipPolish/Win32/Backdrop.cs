using Microsoft.Win32;

namespace ClipPolish.Win32;

/// <summary>Windows 11 のすりガラス(アクリル)と角丸。</summary>
internal static class Backdrop
{
    private const int TransitionsDisabled = 3;
    private const int UseDarkMode = 20;
    private const int CornerPreference = 33;
    private const int SystemBackdropType = 38;

    /// <returns>すりガラスを使えるか。使えなければ、背景は不透明にする。</returns>
    public static bool Apply(IntPtr hwnd)
    {
        Set(hwnd, TransitionsDisabled, 1);
        Set(hwnd, CornerPreference, 2);

        // 22H2 (22621) より前にはこの設定がない
        return Environment.OSVersion.Version.Build >= 22621 && Set(hwnd, SystemBackdropType, 3) && TransparencyOn();
    }

    public static void SetDark(IntPtr hwnd, bool dark) => Set(hwnd, UseDarkMode, dark ? 1 : 0);

    public static bool WindowsIsDark() => Personalize("AppsUseLightTheme") == 0;

    /// <summary>Windows の「透明効果」がオフなら、その設定に合わせる。</summary>
    private static bool TransparencyOn() => Personalize("EnableTransparency") != 0;

    private static int? Personalize(string name) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, null) as int?;

    private static bool Set(IntPtr hwnd, int attribute, int value) =>
        Native.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)) == 0;
}
