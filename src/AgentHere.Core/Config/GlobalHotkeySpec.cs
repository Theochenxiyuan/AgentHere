namespace AgentHere.Core.Config;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
}

public sealed record GlobalHotkeySpec(
    HotkeyModifiers Modifiers,
    string KeyName,
    uint VirtualKeyCode)
{
    private readonly record struct KeyEntry(string CanonicalName, uint VirtualKeyCode, bool IsFunctionKey);

    private static readonly IReadOnlyList<KeyEntry> SupportedKeys = BuildSupportedKeys();

    private static readonly Dictionary<uint, KeyEntry> ByVirtualKey = SupportedKeys
        .ToDictionary(entry => entry.VirtualKeyCode, entry => entry);

    private static readonly Dictionary<string, KeyEntry> ByName = BuildNameLookup();

    public string CanonicalString => Format(Modifiers, KeyName, spaced: false);

    public string DisplayString => Format(Modifiers, KeyName, spaced: true);

    public static bool TryParse(string? text, out GlobalHotkeySpec? spec)
    {
        spec = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        KeyEntry? key = null;

        foreach (var rawPart in parts)
        {
            var token = rawPart.Trim();
            if (TryParseModifier(token, out var modifier))
            {
                modifiers |= modifier;
                continue;
            }

            if (key is not null)
            {
                return false;
            }

            if (!ByName.TryGetValue(token, out var resolvedKey))
            {
                return false;
            }

            key = resolvedKey;
        }

        if (key is null || !HasValidModifiers(modifiers, key.Value.IsFunctionKey))
        {
            return false;
        }

        spec = new GlobalHotkeySpec(modifiers, key.Value.CanonicalName, key.Value.VirtualKeyCode);
        return true;
    }

    public static bool TryCreate(HotkeyModifiers modifiers, uint virtualKeyCode, out GlobalHotkeySpec? spec)
    {
        spec = null;
        if (!ByVirtualKey.TryGetValue(virtualKeyCode, out var entry))
        {
            return false;
        }

        if (!HasValidModifiers(modifiers, entry.IsFunctionKey))
        {
            return false;
        }

        spec = new GlobalHotkeySpec(modifiers, entry.CanonicalName, entry.VirtualKeyCode);
        return true;
    }

    public static string NormalizeGesture(string? text) =>
        TryParse(text, out var spec) && spec is not null
            ? spec.CanonicalString
            : AppSettings.DefaultGlobalHotkeyGesture;

    public static string FormatDisplay(string? text) =>
        TryParse(text, out var spec) && spec is not null
            ? spec.DisplayString
            : FormatDisplay(AppSettings.DefaultGlobalHotkeyGesture);

    private static string Format(HotkeyModifiers modifiers, string keyName, bool spaced)
    {
        var separator = spaced ? " + " : "+";
        var parts = new List<string>(5);
        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        parts.Add(keyName);
        return string.Join(separator, parts);
    }

    private static bool HasValidModifiers(HotkeyModifiers modifiers, bool isFunctionKey)
    {
        if (modifiers == HotkeyModifiers.None)
        {
            return false;
        }

        if (isFunctionKey)
        {
            return true;
        }

        return (modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0;
    }

    private static bool TryParseModifier(string token, out HotkeyModifiers modifier)
    {
        switch (token.ToUpperInvariant())
        {
            case "CTRL":
            case "CONTROL":
                modifier = HotkeyModifiers.Control;
                return true;
            case "ALT":
            case "MENU":
                modifier = HotkeyModifiers.Alt;
                return true;
            case "SHIFT":
                modifier = HotkeyModifiers.Shift;
                return true;
            case "WIN":
            case "WINDOWS":
            case "LWIN":
            case "RWIN":
                modifier = HotkeyModifiers.Win;
                return true;
            default:
                modifier = HotkeyModifiers.None;
                return false;
        }
    }

    private static IReadOnlyList<KeyEntry> BuildSupportedKeys()
    {
        var list = new List<KeyEntry>(64);

        for (var ch = 'A'; ch <= 'Z'; ch++)
        {
            list.Add(new KeyEntry(ch.ToString(), ch, IsFunctionKey: false));
        }

        for (var d = 0; d <= 9; d++)
        {
            list.Add(new KeyEntry(d.ToString(), (uint)('0' + d), IsFunctionKey: false));
        }

        for (var f = 1; f <= 12; f++)
        {
            list.Add(new KeyEntry($"F{f}", (uint)(0x70 + f - 1), IsFunctionKey: true));
        }

        list.Add(new KeyEntry("Space", 0x20, IsFunctionKey: false));
        list.Add(new KeyEntry("Tab", 0x09, IsFunctionKey: false));
        list.Add(new KeyEntry("Enter", 0x0D, IsFunctionKey: false));
        list.Add(new KeyEntry("Insert", 0x2D, IsFunctionKey: false));
        list.Add(new KeyEntry("Delete", 0x2E, IsFunctionKey: false));
        list.Add(new KeyEntry("Home", 0x24, IsFunctionKey: false));
        list.Add(new KeyEntry("End", 0x23, IsFunctionKey: false));
        list.Add(new KeyEntry("PageUp", 0x21, IsFunctionKey: false));
        list.Add(new KeyEntry("PageDown", 0x22, IsFunctionKey: false));
        list.Add(new KeyEntry("Left", 0x25, IsFunctionKey: false));
        list.Add(new KeyEntry("Up", 0x26, IsFunctionKey: false));
        list.Add(new KeyEntry("Right", 0x27, IsFunctionKey: false));
        list.Add(new KeyEntry("Down", 0x28, IsFunctionKey: false));
        list.Add(new KeyEntry("`", 0xC0, IsFunctionKey: false));
        list.Add(new KeyEntry("-", 0xBD, IsFunctionKey: false));
        list.Add(new KeyEntry("=", 0xBB, IsFunctionKey: false));
        list.Add(new KeyEntry("[", 0xDB, IsFunctionKey: false));
        list.Add(new KeyEntry("]", 0xDD, IsFunctionKey: false));
        list.Add(new KeyEntry(";", 0xBA, IsFunctionKey: false));
        list.Add(new KeyEntry("'", 0xDE, IsFunctionKey: false));
        list.Add(new KeyEntry(",", 0xBC, IsFunctionKey: false));
        list.Add(new KeyEntry(".", 0xBE, IsFunctionKey: false));
        list.Add(new KeyEntry("/", 0xBF, IsFunctionKey: false));
        list.Add(new KeyEntry("\\", 0xDC, IsFunctionKey: false));

        return list;
    }

    private static Dictionary<string, KeyEntry> BuildNameLookup()
    {
        var map = new Dictionary<string, KeyEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in SupportedKeys)
        {
            map[entry.CanonicalName] = entry;
        }

        // Common aliases for digits, Space, Enter, navigation, and OEM punctuation
        for (var d = 0; d <= 9; d++)
        {
            var entry = ByVirtualKey[(uint)('0' + d)];
            map[$"D{d}"] = entry;
        }

        map["Spacebar"] = ByVirtualKey[0x20];
        map["Return"] = ByVirtualKey[0x0D];
        map["Prior"] = ByVirtualKey[0x21];
        map["Next"] = ByVirtualKey[0x22];
        map["Oem3"] = ByVirtualKey[0xC0];
        map["OemTilde"] = ByVirtualKey[0xC0];
        map["OemMinus"] = ByVirtualKey[0xBD];
        map["OemPlus"] = ByVirtualKey[0xBB];
        map["OemOpenBrackets"] = ByVirtualKey[0xDB];
        map["OemCloseBrackets"] = ByVirtualKey[0xDD];
        map["OemSemicolon"] = ByVirtualKey[0xBA];
        map["Oem1"] = ByVirtualKey[0xBA];
        map["OemQuotes"] = ByVirtualKey[0xDE];
        map["Oem7"] = ByVirtualKey[0xDE];
        map["OemComma"] = ByVirtualKey[0xBC];
        map["OemPeriod"] = ByVirtualKey[0xBE];
        map["OemQuestion"] = ByVirtualKey[0xBF];
        map["Oem2"] = ByVirtualKey[0xBF];
        map["OemPipe"] = ByVirtualKey[0xDC];
        map["Oem5"] = ByVirtualKey[0xDC];

        return map;
    }
}
