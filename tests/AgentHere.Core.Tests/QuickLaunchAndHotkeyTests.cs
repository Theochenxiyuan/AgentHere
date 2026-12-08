using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class QuickLaunchAndHotkeyTests
{
    [Fact]
    public void GlobalHotkeySpec_ParsesFormatsAndRejectsUnsafeCombos()
    {
        Assert.True(GlobalHotkeySpec.TryParse("alt+space", out var altSpace));
        Assert.NotNull(altSpace);
        Assert.Equal("Alt+Space", altSpace.CanonicalString);
        Assert.Equal("Alt + Space", altSpace.DisplayString);
        Assert.Equal(HotkeyModifiers.Alt, altSpace.Modifiers);
        Assert.Equal(0x20u, altSpace.VirtualKeyCode);

        Assert.True(GlobalHotkeySpec.TryParse("Shift+Ctrl+Win+a", out var combo));
        Assert.NotNull(combo);
        Assert.Equal("Ctrl+Shift+Win+A", combo.CanonicalString);
        Assert.Equal("Ctrl + Shift + Win + A", combo.DisplayString);

        // Function keys allow Shift-only modifier
        Assert.True(GlobalHotkeySpec.TryParse("Shift+F8", out var fnCombo));
        Assert.NotNull(fnCombo);
        Assert.Equal("Shift+F8", fnCombo.CanonicalString);

        // Bare key or Shift+letter must be rejected
        Assert.False(GlobalHotkeySpec.TryParse("Space", out _));
        Assert.False(GlobalHotkeySpec.TryParse("Shift+A", out _));
        Assert.False(GlobalHotkeySpec.TryParse("Ctrl+Alt", out _));
        Assert.False(GlobalHotkeySpec.TryParse("", out _));

        Assert.Equal(AppSettings.DefaultGlobalHotkeyGesture, GlobalHotkeySpec.NormalizeGesture("Shift+A"));
    }

    [Fact]
    public void WorkingDirectoryResolver_FollowsFallbackPriorityAndUnboundCapability()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"D:\Work\captured",
            @"D:\Work\default",
            @"C:\Users\alice",
        };
        bool Exists(string p) => existing.Contains(p);

        // 1. Captured directory wins even for unbound-capable targets
        var captured = WorkingDirectoryResolver.Resolve(
            capturedDirectory: @"D:\Work\captured\",
            configuredDefaultDirectory: @"D:\Work\default",
            scratchDirectory: @"C:\Users\alice\AgentHere",
            requiresWorkingDirectory: false,
            directoryExists: Exists);
        Assert.False(captured.IsUnbound);
        Assert.Equal(WorkingDirectorySource.Captured, captured.Source);
        Assert.Equal(@"D:\Work\captured", captured.Directory);

        // 2. Unbound when target does not require working directory and nothing captured
        var unbound = WorkingDirectoryResolver.Resolve(
            capturedDirectory: null,
            configuredDefaultDirectory: @"D:\Work\default",
            scratchDirectory: @"C:\Users\alice\AgentHere",
            requiresWorkingDirectory: false,
            directoryExists: Exists);
        Assert.True(unbound.IsUnbound);
        Assert.Equal(WorkingDirectorySource.Unbound, unbound.Source);
        Assert.Null(unbound.Directory);

        // 3. Configured default directory when valid
        var configured = WorkingDirectoryResolver.Resolve(
            capturedDirectory: @"D:\Missing",
            configuredDefaultDirectory: @"D:\Work\default",
            scratchDirectory: @"C:\Users\alice\AgentHere",
            requiresWorkingDirectory: true,
            directoryExists: Exists);
        Assert.Equal(WorkingDirectorySource.ConfiguredDefault, configured.Source);
        Assert.Equal(@"D:\Work\default", configured.Directory);

        // 4. Empty or stale default falls back to the scratch folder
        var emptyDefault = WorkingDirectoryResolver.Resolve(
            capturedDirectory: null,
            configuredDefaultDirectory: null,
            scratchDirectory: @"C:\Users\alice\AgentHere",
            requiresWorkingDirectory: true,
            directoryExists: Exists);
        Assert.Equal(WorkingDirectorySource.Scratch, emptyDefault.Source);
        Assert.Equal(@"C:\Users\alice\AgentHere", emptyDefault.Directory);

        var staleDefault = WorkingDirectoryResolver.Resolve(
            capturedDirectory: null,
            configuredDefaultDirectory: @"D:\DeletedDefault",
            scratchDirectory: @"C:\Users\alice\AgentHere",
            requiresWorkingDirectory: true,
            directoryExists: Exists);
        Assert.Equal(WorkingDirectorySource.Scratch, staleDefault.Source);
        Assert.Equal(@"C:\Users\alice\AgentHere", staleDefault.Directory);
    }

    [Fact]
    public void WorkingDirectoryResolver_ResolveDirectLaunchDirectory_FiltersAmbientAndHonorsExplicitArgument()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\Windows\System32",
            @"C:\Program Files\AgentHere",
            @"C:\Users\alice",
            @"D:\Projects\demo",
            @"D:\Projects\demo\sub",
        };
        bool Exists(string p) => existing.Contains(p);

        string?[] ambient =
        [
            @"C:\Program Files\AgentHere\",
            @"C:\Windows\System32",
            @"C:\Users\alice",
        ];

        // Ambient launch directories (System32, install folder, user profile) return null so fallback chain runs
        Assert.Null(WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
            explicitDirectoryArgument: null,
            processCurrentDirectory: @"C:\Windows\System32",
            ambientDirectories: ambient,
            directoryExists: Exists));
        Assert.Null(WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
            explicitDirectoryArgument: null,
            processCurrentDirectory: @"C:\Program Files\AgentHere",
            ambientDirectories: ambient,
            directoryExists: Exists));
        Assert.Null(WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
            explicitDirectoryArgument: null,
            processCurrentDirectory: @"C:\Users\alice\",
            ambientDirectories: ambient,
            directoryExists: Exists));

        // Real project directory from terminal is preserved
        Assert.Equal(
            @"D:\Projects\demo",
            WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
                explicitDirectoryArgument: null,
                processCurrentDirectory: @"D:\Projects\demo\",
                ambientDirectories: ambient,
                directoryExists: Exists));

        // Explicit argument bypasses ambient filter (e.g. `agenthere .` from user profile)
        Assert.Equal(
            @"C:\Users\alice",
            WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
                explicitDirectoryArgument: ".",
                processCurrentDirectory: @"C:\Users\alice",
                ambientDirectories: ambient,
                directoryExists: Exists));

        // Explicit relative directory resolves against processCurrentDirectory
        Assert.Equal(
            @"D:\Projects\demo\sub",
            WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
                explicitDirectoryArgument: "sub",
                processCurrentDirectory: @"D:\Projects\demo",
                ambientDirectories: ambient,
                directoryExists: Exists));

        // Non-existent explicit argument returns null instead of falling back to process CWD
        Assert.Null(WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
            explicitDirectoryArgument: @"D:\Projects\missing",
            processCurrentDirectory: @"D:\Projects\demo",
            ambientDirectories: ambient,
            directoryExists: Exists));
    }

    [Fact]
    public void WorkingDirectoryResolver_UpdateRecentDirectories_DeduplicatesAndCaps()
    {
        var updated = WorkingDirectoryResolver.UpdateRecentDirectories(
            [@"D:\A", @"D:\B", @"D:\C"],
            @"D:\b\",
            maxItems: 3);

        Assert.Equal([@"D:\b", @"D:\A", @"D:\C"], updated);

        var capped = WorkingDirectoryResolver.UpdateRecentDirectories(updated, @"D:\D", maxItems: 3);
        Assert.Equal([@"D:\D", @"D:\b", @"D:\A"], capped);
    }

    [Fact]
    public void EntryTargetResolver_SeparatesExplorerAndQuickLaunchMemoryAndFixedDefaults()
    {
        IReadOnlyList<TargetProfile> activeTargets =
        [
            new TargetProfile { Id = "pi", DisplayName = "Pi", Executable = "pi" },
            new TargetProfile { Id = "codex", DisplayName = "Codex", Executable = "codex" },
            new TargetProfile { Id = "claude", DisplayName = "Claude", Executable = "claude" },
        ];

        var rememberedSettings = new AppSettings
        {
            LastTargetId = "pi",
            LastQuickLaunchTargetId = "codex",
        };

        Assert.Equal("pi", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.ExplorerContextMenu, rememberedSettings, activeTargets));
        Assert.Equal("codex", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.QuickLaunch, rememberedSettings, activeTargets));

        var fixedSettings = rememberedSettings with
        {
            ExplorerDefaultTargetId = "claude",
            QuickLaunchDefaultTargetId = "pi",
        };

        Assert.Equal("claude", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.ExplorerContextMenu, fixedSettings, activeTargets));
        Assert.Equal("pi", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.QuickLaunch, fixedSettings, activeTargets));

        // Disabled fixed default falls back cleanly
        var disabledFixed = fixedSettings with { QuickLaunchDefaultTargetId = "removed-agent" };
        Assert.Equal("codex", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.QuickLaunch, disabledFixed, activeTargets));
    }

    [Fact]
    public void EntryTargetResolver_RememberSelection_RoundTripsPerEntry()
    {
        IReadOnlyList<TargetProfile> activeTargets =
        [
            new TargetProfile { Id = "omp", DisplayName = "OMP", Executable = "omp" },
            new TargetProfile { Id = "pi", DisplayName = "Pi", Executable = "pi" },
            new TargetProfile { Id = "codex", DisplayName = "Codex", Executable = "codex" },
        ];

        var settings = new AppSettings { LastTargetId = "omp", LastQuickLaunchTargetId = "omp" };

        var afterExplorer = EntryTargetResolver.RememberSelection(LauncherEntryKind.ExplorerContextMenu, settings, "pi");
        Assert.Equal("pi", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.ExplorerContextMenu, afterExplorer, activeTargets));
        Assert.Equal("omp", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.QuickLaunch, afterExplorer, activeTargets));

        var afterQuick = EntryTargetResolver.RememberSelection(LauncherEntryKind.QuickLaunch, afterExplorer, "codex");
        Assert.Equal("pi", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.ExplorerContextMenu, afterQuick, activeTargets));
        Assert.Equal("codex", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.QuickLaunch, afterQuick, activeTargets));

        var fixedDefault = afterQuick with { ExplorerDefaultTargetId = "omp" };
        var afterFixed = EntryTargetResolver.RememberSelection(LauncherEntryKind.ExplorerContextMenu, fixedDefault, "codex");
        Assert.Equal("omp", EntryTargetResolver.ResolveInitialTargetId(LauncherEntryKind.ExplorerContextMenu, afterFixed, activeTargets));
    }

    [Fact]
    public void SelectionCapturePolicy_NormalizesClampsAndProtectsTerminals()
    {
        Assert.Null(SelectionCapturePolicy.NormalizeAndClamp(null));
        Assert.Null(SelectionCapturePolicy.NormalizeAndClamp("   \r\n\t  "));

        var normal = SelectionCapturePolicy.NormalizeAndClamp("line 1\r\nline 2\r\n");
        Assert.NotNull(normal);
        Assert.Equal(2, normal.LineCount);
        Assert.False(normal.WasTruncated);
        Assert.Equal(14, normal.OriginalLength);

        var huge = new string('x', SelectionCapturePolicy.MaxSelectedTextLength + 250);
        var clamped = SelectionCapturePolicy.NormalizeAndClamp(huge);
        Assert.NotNull(clamped);
        Assert.True(clamped.WasTruncated);
        Assert.Equal(SelectionCapturePolicy.MaxSelectedTextLength, clamped.ClampedLength);
        Assert.Equal(SelectionCapturePolicy.MaxSelectedTextLength + 250, clamped.OriginalLength);
        Assert.True(clamped.PreviewText.Length <= SelectionCapturePolicy.PreviewMaxLength + 2);

        // Terminal hosts must always be blocked from Ctrl+C fallback
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("WindowsTerminal", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("wezterm-gui.exe", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("herdr-app.exe", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("kero.exe", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("tern.exe", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("pwsh", null));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("unknown", "CASCADIA_HOSTING_WINDOW_CLASS"));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("unknown", "ConsoleWindowClass"));

        // File Explorer windows and the desktop never need the Ctrl+C fallback
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("explorer", "CabinetWClass"));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("explorer", "ExploreWClass"));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("explorer", "Progman"));
        Assert.True(SelectionCapturePolicy.IsClipboardFallbackBlocked("explorer", "WorkerW"));

        // Regular editor/browser apps are allowed
        Assert.False(SelectionCapturePolicy.IsClipboardFallbackBlocked("Code.exe", "Chrome_WidgetWin_1"));
        Assert.False(SelectionCapturePolicy.IsClipboardFallbackBlocked("notepad", "Notepad"));
    }
}
