namespace AgentHere.Core.Config;

public static class LauncherShortcutMap
{
    public const string Global = "globalHotkey";
    public const string CycleTarget = "cycleTarget";
    public const string PreviousTarget = "previousTarget";
    public const string CycleLaunchMode = "cycleLaunchMode";
    public const string PreviousLaunchMode = "previousLaunchMode";
    public const string CycleModel = "cycleModel";
    public const string PreviousModel = "previousModel";

    // Only forward shortcuts are configurable; each reverse action is its forward gesture plus Shift.
    public static IReadOnlyDictionary<string, GlobalHotkeySpec> Defaults { get; } =
        new Dictionary<string, GlobalHotkeySpec>
        {
            [Global] = Parse(AppSettings.DefaultGlobalHotkeyGesture),
            [CycleTarget] = Parse("Alt+T"),
            [CycleLaunchMode] = Parse("Alt+L"),
            [CycleModel] = Parse("Alt+M"),
        }.AsReadOnly();

    private static readonly IReadOnlyDictionary<string, string> ReverseActions =
        new Dictionary<string, string>
        {
            [CycleTarget] = PreviousTarget,
            [CycleLaunchMode] = PreviousLaunchMode,
            [CycleModel] = PreviousModel,
        }.AsReadOnly();

    public static Dictionary<string, GlobalHotkeySpec> Resolve(AppSettings settings)
    {
        var bindings = new Dictionary<string, GlobalHotkeySpec>(Defaults)
        {
            [Global] = Parse(GlobalHotkeySpec.NormalizeGesture(settings.GlobalHotkeyGesture)),
        };
        if (settings.LauncherShortcuts is { } overrides)
        {
            foreach (var (action, gesture) in overrides)
            {
                bindings[action] = Parse(gesture);
            }
        }

        return bindings;
    }

    /// <summary>Returns the reverse gesture for a forward action, or null when the forward gesture already uses Shift.</summary>
    public static GlobalHotkeySpec? GetReverse(string action, GlobalHotkeySpec forward) =>
        ReverseActions.ContainsKey(action) && !forward.Modifiers.HasFlag(HotkeyModifiers.Shift)
            ? forward with { Modifiers = forward.Modifiers | HotkeyModifiers.Shift }
            : null;

    /// <summary>Looks up a configured or derived action, such as <see cref="PreviousTarget"/>.</summary>
    public static GlobalHotkeySpec? Get(IReadOnlyDictionary<string, GlobalHotkeySpec> bindings, string action) =>
        Expand(bindings).FirstOrDefault(binding => binding.Action == action).Spec;

    public static string? Match(
        IReadOnlyDictionary<string, GlobalHotkeySpec> bindings, HotkeyModifiers modifiers, uint virtualKey)
    {
        foreach (var (action, _, spec) in Expand(bindings))
        {
            if (action != Global && spec.Modifiers == modifiers && spec.VirtualKeyCode == virtualKey)
            {
                return action;
            }
        }

        return null;
    }

    public static string? GetConflict(
        string action, GlobalHotkeySpec candidate, IReadOnlyDictionary<string, GlobalHotkeySpec> bindings)
    {
        var reverse = GetReverse(action, candidate);
        if ((ReservedBy(action, candidate) ?? (reverse is null ? null : ReservedBy(action, reverse))) is { } reserved)
        {
            return reserved;
        }

        foreach (var (other, owner, spec) in Expand(bindings))
        {
            if (owner != action && (spec == candidate || spec == reverse))
            {
                return other;
            }
        }

        return null;
    }

    // These keys are not valid global gestures, but the editor can still name their existing actions.
    public static string? GetInvalidGestureConflict(string text) =>
        text.Replace(" ", "").ToUpperInvariant() switch
        {
            "ENTER" or "RETURN" => "send",
            "SHIFT+ENTER" or "SHIFT+RETURN" => "newLine",
            "SHIFT+INSERT" => "paste",
            "TAB" => "complete",
            "ESC" or "ESCAPE" => "dismiss",
            "UP" or "DOWN" or "↑" or "↓" => "browse",
            "CTRL+ESC" or "CTRL+ESCAPE" or "CTRL+SHIFT+ESC" or "CTRL+SHIFT+ESCAPE" => "system",
            _ => null,
        };

    internal static IReadOnlyDictionary<string, string>? NormalizeOverrides(IReadOnlyDictionary<string, string>? values)
    {
        if (values is not { Count: > 0 })
        {
            return null;
        }

        var overrides = new Dictionary<string, GlobalHotkeySpec>();
        foreach (var (action, gesture) in values)
        {
            if (action != Global && Defaults.TryGetValue(action, out var fallback) &&
                GlobalHotkeySpec.TryParse(gesture, out var spec) && spec is not null && spec != fallback)
            {
                overrides[action] = spec;
            }
        }

        // A fallback can collide with another override. Resolve chains without losing valid swaps.
        while (overrides.Count > 0)
        {
            var effective = Defaults.Where(pair => pair.Key != Global)
                .ToDictionary(pair => pair.Key, pair => overrides.GetValueOrDefault(pair.Key, pair.Value));
            var conflicts = overrides.Keys.Where(action => GetConflict(action, effective[action], effective) is not null).ToArray();
            if (conflicts.Length == 0)
            {
                return overrides.ToDictionary(pair => pair.Key, pair => pair.Value.CanonicalString).AsReadOnly();
            }

            foreach (var action in conflicts)
            {
                overrides.Remove(action);
            }
        }

        return null;
    }

    private static IEnumerable<(string Action, string Owner, GlobalHotkeySpec Spec)> Expand(
        IReadOnlyDictionary<string, GlobalHotkeySpec> bindings)
    {
        foreach (var (action, spec) in bindings)
        {
            yield return (action, action, spec);
            if (GetReverse(action, spec) is { } reverse)
            {
                yield return (ReverseActions[action], action, reverse);
            }
        }
    }

    private static string? ReservedBy(string action, GlobalHotkeySpec spec)
    {
        return spec.CanonicalString switch
        {
            "Alt+Tab" or "Alt+Shift+Tab" or "Ctrl+Alt+Tab" or "Alt+F4" or "Ctrl+Alt+Delete"
                or "Win+Tab" or "Win+L" or "Ctrl+Alt+Shift+Tab" => "system",
            "Ctrl+Enter" => "openAgent",
            "Ctrl+V" => "paste",
            "Ctrl+S" => "save",
            "Ctrl+Shift+C" => "copyResult",
            "Alt+1" or "Alt+2" or "Alt+3" => "templateChips",
            "Ctrl+A" or "Ctrl+C" or "Ctrl+X" or "Ctrl+Z" or "Ctrl+Y" or "Ctrl+Insert" => "editing",
            _ when action != Global && (spec.Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt)) == 0 => "modifiers",
            _ => null,
        };
    }

    private static GlobalHotkeySpec Parse(string gesture) =>
        GlobalHotkeySpec.TryParse(gesture, out var spec) && spec is not null
            ? spec
            : throw new ArgumentException("Invalid shortcut.", nameof(gesture));
}
