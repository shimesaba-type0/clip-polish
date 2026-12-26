using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ClipPolish.Core;

public enum PanelPlace
{
    Mouse,
    Caret,
}

public enum Look
{
    Auto,
    Light,
    Dark,
}

/// <summary>ウィンドウの大きさ。拡大率 100% のときの画素で持つ。</summary>
public sealed record PanelSize(int Width, int Height);

public sealed class Settings
{
    public const int GlassMin = 25;
    public const int GlassMax = 95;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public KeepFor Keep { get; set; } = KeepFor.UntilPowerOff;
    public bool ClearOnLock { get; set; }
    public bool ClearOnSleep { get; set; }
    public PanelPlace Place { get; set; } = PanelPlace.Mouse;
    public Look Look { get; set; } = Look.Auto;

    /// <summary>ガラスの濃さ(%)。大きいほど、うしろが透けない。</summary>
    public int Glass { get; set; } = 62;

    public string OpenKey { get; set; } = "Ctrl+Alt+V";
    public string CaptureKey { get; set; } = "Ctrl+Alt+P";
    public string DelayedCaptureKey { get; set; } = "Ctrl+Alt+Shift+P";
    public int CaptureDelaySeconds { get; set; } = 3;

    /// <summary>撮影のキーで呼ぶアプリ。</summary>
    public CaptureApp CaptureWith { get; set; } = CaptureApp.SnippingTool;

    /// <summary>flameshot.exe の場所。空なら、ふつう入っている場所から探す。</summary>
    public string FlameshotPath { get; set; } = "";
    public string FlameshotArguments { get; set; } = CaptureCommand.FlameshotButtons;

    /// <summary>「その他」で呼ぶ exe と引数。</summary>
    public string CapturePath { get; set; } = "";
    public string CaptureArguments { get; set; } = "";

    /// <summary>手で変えた大きさを、一覧や切り抜きなどの画面ごとに持つ。変えていない画面は入らない。</summary>
    public Dictionary<string, PanelSize> Sizes { get; set; } = [];

    /// <summary>履歴に残さないアプリ。実行ファイルの名前(.exe はあってもなくてもよい)。</summary>
    public List<string> ExcludedApps { get; set; } = [.. Exclusion.PasswordManagers];

    public static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Json) ?? new Settings();
        s.Repair();
        return s;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>手で書き換えられたファイルでも動くよう、おかしな値を既定に戻す。</summary>
    private void Repair()
    {
        var d = new Settings();
        if (!Enum.IsDefined(Keep)) Keep = d.Keep;
        if (!Enum.IsDefined(Place)) Place = d.Place;
        if (!Enum.IsDefined(Look)) Look = d.Look;
        Glass = Math.Clamp(Glass, GlassMin, GlassMax);
        CaptureDelaySeconds = Math.Clamp(CaptureDelaySeconds, 1, 30);
        if (!Hotkey.TryParse(OpenKey, out _)) OpenKey = d.OpenKey;
        if (!Hotkey.TryParse(CaptureKey, out _)) CaptureKey = d.CaptureKey;
        if (!Hotkey.TryParse(DelayedCaptureKey, out _)) DelayedCaptureKey = d.DelayedCaptureKey;
        ExcludedApps ??= d.ExcludedApps;
        if (!Enum.IsDefined(CaptureWith)) CaptureWith = d.CaptureWith;
        FlameshotArguments = CaptureCommand.FlameshotArguments(FlameshotArguments);
        FlameshotPath ??= "";
        CapturePath ??= "";
        CaptureArguments ??= "";
        Sizes = (Sizes ?? []).Where(s => s.Value is { Width: >= 200 and <= 10000, Height: >= 200 and <= 10000 }).ToDictionary();
    }
}
