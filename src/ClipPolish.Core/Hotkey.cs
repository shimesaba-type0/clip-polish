namespace ClipPolish.Core;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Ctrl = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>"Ctrl+Alt+V" のような文字と、Windows に渡すキー番号とを行き来する。</summary>
public readonly record struct Hotkey(HotkeyModifiers Modifiers, int VirtualKey)
{
    private static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28,
        ["PrtSc"] = 0x2C, ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Pause"] = 0x13,
    };

    /// <summary>
    /// ふつうの文字入力や Ctrl+V などの決まった操作を奪わないよう、修飾キーを2つ以上か Win を求める。
    /// F キーと PrtSc と Pause だけは単独でもよい。
    /// </summary>
    public bool IsUsable =>
        KeyName(VirtualKey) is not null
        && (Modifiers.HasFlag(HotkeyModifiers.Win)
            || int.PopCount((int)Modifiers) >= 2
            || VirtualKey is (>= 0x70 and <= 0x87) or 0x2C or 0x13);

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var mods = HotkeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!Enum.TryParse<HotkeyModifiers>(part, ignoreCase: true, out var m) || !Enum.IsDefined(m) || m == HotkeyModifiers.None)
            {
                return false;
            }

            mods |= m;
        }

        if (KeyCode(parts[^1]) is not { } vk)
        {
            return false;
        }

        hotkey = new Hotkey(mods, vk);
        return hotkey.IsUsable;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        parts.Add(KeyName(VirtualKey) ?? "?");
        return string.Join('+', parts);
    }

    private static int? KeyCode(string name)
    {
        if (name.Length == 1 && char.ToUpperInvariant(name[0]) is var c and ((>= 'A' and <= 'Z') or (>= '0' and <= '9')))
        {
            return c;
        }

        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name.AsSpan(1), out var f) && f is >= 1 and <= 24)
        {
            return 0x6F + f;
        }

        return Named.TryGetValue(name, out var vk) ? vk : null;
    }

    private static string? KeyName(int vk) => vk switch
    {
        (>= 'A' and <= 'Z') or (>= '0' and <= '9') => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        _ => Named.FirstOrDefault(n => n.Value == vk).Key,
    };
}
