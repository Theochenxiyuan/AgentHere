using AgentHere.Core.Config;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class LauncherShortcutMapTests
{
    [Fact]
    public void OnlyForwardShortcutsAreConfigurable()
    {
        Assert.Equal(["globalHotkey", "cycleTarget", "cycleLaunchMode", "cycleModel"], LauncherShortcutMap.Defaults.Keys);
    }

    [Theory]
    [InlineData("Alt+T", "cycleTarget")]
    [InlineData("Alt+Shift+T", "previousTarget")]
    [InlineData("Alt+L", "cycleLaunchMode")]
    [InlineData("Alt+Shift+L", "previousLaunchMode")]
    [InlineData("Alt+M", "cycleModel")]
    [InlineData("Alt+Shift+M", "previousModel")]
    [InlineData("Alt+Space", null)]
    [InlineData("Ctrl+T", null)]
    [InlineData("Alt+Tab", null)]
    public void DefaultsMatchExactly(string gesture, string? action)
    {
        var bindings = LauncherShortcutMap.Resolve(DefaultConfigFactory.CreateDefaultSettings());
        Assert.True(GlobalHotkeySpec.TryParse(gesture, out var key));
        Assert.Equal(action, LauncherShortcutMap.Match(bindings, key!.Modifiers, key.VirtualKeyCode));
        Assert.Null(LauncherShortcutMap.Match(bindings, HotkeyModifiers.None, 0x09));
        Assert.Null(LauncherShortcutMap.Match(bindings, HotkeyModifiers.Shift, 0x09));
    }

    [Fact]
    public void ReverseFollowsForwardAndDisappearsWhenForwardUsesShift()
    {
        var settings = new AppSettings
        {
            LauncherShortcuts = new Dictionary<string, string>
            {
                ["cycleTarget"] = "Ctrl+J",
                ["cycleModel"] = "Ctrl+Shift+K",
            },
        };
        var bindings = LauncherShortcutMap.Resolve(settings);
        Assert.Equal("Ctrl+Shift+J", LauncherShortcutMap.Get(bindings, "previousTarget")!.CanonicalString);
        Assert.Equal("previousTarget", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Control | HotkeyModifiers.Shift, 'J'));
        Assert.Null(LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'T'));
        Assert.Null(LauncherShortcutMap.Get(bindings, "previousModel"));
        Assert.Equal("cycleModel", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Control | HotkeyModifiers.Shift, 'K'));
        Assert.Null(LauncherShortcutMap.GetReverse("globalHotkey", bindings["globalHotkey"]));
    }

    [Theory]
    [InlineData("Shift+F2", "modifiers")]
    [InlineData("Win+G", "modifiers")]
    [InlineData("Ctrl+Return", "openAgent")]
    [InlineData("Control+v", "paste")]
    [InlineData("Ctrl+S", "save")]
    [InlineData("Shift+Ctrl+C", "copyResult")]
    [InlineData("Alt+D1", "templateChips")]
    [InlineData("Alt+2", "templateChips")]
    [InlineData("Alt+3", "templateChips")]
    [InlineData("Alt+F4", "system")]
    [InlineData("Alt+Tab", "system")]
    [InlineData("Alt+Shift+Tab", "system")]
    [InlineData("Ctrl+Alt+Shift+Tab", "system")]
    [InlineData("Ctrl+Alt+Delete", "system")]
    [InlineData("Win+L", "system")]
    [InlineData("Win+Tab", "system")]
    [InlineData("Ctrl+C", "editing")]
    [InlineData("Alt+L", "cycleLaunchMode")]
    [InlineData("Shift+Alt+M", "previousModel")]
    [InlineData("Ctrl+F8", "globalHotkey")]
    [InlineData("Alt+T", null)]
    [InlineData("Alt+Shift+T", null)]
    [InlineData("Alt+P", null)]
    public void ValidationIdentifiesConflictingAction(string gesture, string? conflict)
    {
        var bindings = LauncherShortcutMap.Resolve(new AppSettings { GlobalHotkeyGesture = "Ctrl+F8" });
        Assert.True(GlobalHotkeySpec.TryParse(gesture, out var key));
        Assert.Equal(conflict, LauncherShortcutMap.GetConflict("cycleTarget", key!, bindings));
    }

    [Fact]
    public void DerivedReverseCannotTakeTheGlobalShortcut()
    {
        var bindings = LauncherShortcutMap.Resolve(new AppSettings { GlobalHotkeyGesture = "Ctrl+Shift+F7" });
        Assert.True(GlobalHotkeySpec.TryParse("Ctrl+F7", out var key));
        Assert.Equal("globalHotkey", LauncherShortcutMap.GetConflict("cycleTarget", key!, bindings));
        Assert.Equal("previousTarget", LauncherShortcutMap.GetConflict("globalHotkey", key! with { Modifiers = key.Modifiers | HotkeyModifiers.Shift },
            new Dictionary<string, GlobalHotkeySpec>(bindings) { ["cycleTarget"] = key }));
    }

    [Fact]
    public void GlobalRecorderAlsoRejectsLauncherConflicts()
    {
        var bindings = LauncherShortcutMap.Defaults;
        Assert.Equal("cycleTarget", LauncherShortcutMap.GetConflict("globalHotkey", bindings["cycleTarget"], bindings));
        Assert.True(GlobalHotkeySpec.TryParse("Alt+Shift+L", out var reverse));
        Assert.Equal("previousLaunchMode", LauncherShortcutMap.GetConflict("globalHotkey", reverse!, bindings));
        Assert.True(GlobalHotkeySpec.TryParse("Win+G", out var key));
        Assert.Null(LauncherShortcutMap.GetConflict("globalHotkey", key!, bindings));
    }

    [Fact]
    public void ForwardKeyCannotCollideWithAnotherActionsReverse()
    {
        var bindings = new Dictionary<string, GlobalHotkeySpec>(LauncherShortcutMap.Defaults);
        Assert.True(GlobalHotkeySpec.TryParse("Alt+Shift+M", out var shifted));
        Assert.Equal("previousModel", LauncherShortcutMap.GetConflict("cycleTarget", shifted!, bindings));
        bindings["cycleTarget"] = shifted!;
        Assert.Equal("cycleTarget", LauncherShortcutMap.GetConflict("cycleModel", bindings["cycleModel"], bindings));
    }

    [Theory]
    [InlineData("Enter", "send")]
    [InlineData("Shift + Return", "newLine")]
    [InlineData("shift+insert", "paste")]
    [InlineData("Tab", "complete")]
    [InlineData("Esc", "dismiss")]
    [InlineData("Up", "browse")]
    [InlineData("↓", "browse")]
    [InlineData("Ctrl + Shift + Esc", "system")]
    [InlineData("invalid", null)]
    public void UnbindableKeysNameTheirExistingAction(string gesture, string? conflict)
    {
        Assert.False(GlobalHotkeySpec.TryParse(gesture, out _));
        Assert.Equal(conflict, LauncherShortcutMap.GetInvalidGestureConflict(gesture));
    }

    [Fact]
    public void ExistingGlobalShortcutIsPreservedAndItsConflictCanBeResolved()
    {
        var bindings = LauncherShortcutMap.Resolve(new AppSettings { GlobalHotkeyGesture = "Alt+T" });
        Assert.Equal("Alt+T", bindings["globalHotkey"].CanonicalString);
        Assert.Equal("globalHotkey", LauncherShortcutMap.GetConflict("cycleTarget", bindings["cycleTarget"], bindings));
        Assert.True(GlobalHotkeySpec.TryParse("Ctrl+T", out var replacement));
        bindings["cycleTarget"] = replacement!;
        Assert.Null(LauncherShortcutMap.GetConflict("globalHotkey", bindings["globalHotkey"], bindings));
        Assert.Null(LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt, 'T'));
        Assert.Equal("cycleTarget", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Control, 'T'));
    }

    [Fact]
    public void InvalidOverridesFallBackWithoutBreakingValidSwaps()
    {
        var settings = new AppSettings
        {
            LauncherShortcuts = new Dictionary<string, string>
            {
                ["cycleTarget"] = "Alt+M",
                ["cycleModel"] = "Alt+T",
                ["cycleLaunchMode"] = "Ctrl+V",
                ["previousTarget"] = "Alt+B",
                ["unknown"] = "Alt+B",
            },
        };
        Assert.Equal(2, settings.LauncherShortcuts!.Count);
        var bindings = LauncherShortcutMap.Resolve(settings);
        Assert.Equal("cycleModel", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt, 'T'));
        Assert.Equal("cycleTarget", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt, 'M'));
        Assert.Equal("previousModel", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'T'));
        Assert.Equal(4, bindings.Count);
    }

    [Fact]
    public void OverrideCollidingWithDerivedReverseFallsBack()
    {
        var settings = new AppSettings
        {
            LauncherShortcuts = new Dictionary<string, string>
            {
                ["cycleTarget"] = "Alt+Shift+M",
                ["cycleModel"] = "Ctrl+Alt+Tab",
                ["cycleLaunchMode"] = "Alt+K",
            },
        };
        var kept = Assert.Single(settings.LauncherShortcuts!);
        Assert.Equal(("cycleLaunchMode", "Alt+K"), (kept.Key, kept.Value));
        var bindings = LauncherShortcutMap.Resolve(settings);
        Assert.Equal("previousTarget", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'T'));
        Assert.Equal("previousModel", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'M'));
        Assert.Equal("previousLaunchMode", LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'K'));
    }
}
