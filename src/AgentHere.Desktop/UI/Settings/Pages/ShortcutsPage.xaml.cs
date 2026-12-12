using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Settings.Controls;
using static AgentHere.Core.Config.LauncherShortcutMap;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class ShortcutsPage : System.Windows.Controls.UserControl
{
    private readonly List<ShortcutRow> _rows = [];
    private readonly Dictionary<GlobalHotkeySpec, HotkeyRegistrationStatusKind> _probes = [];
    private IReadOnlyDictionary<string, GlobalHotkeySpec> _committed = Defaults;
    private ISettingsPageHost? _host;
    private bool _updating;

    public ShortcutsPage()
    {
        InitializeComponent();
        foreach (var action in Defaults.Keys)
        {
            var row = new ShortcutRow(action);
            row.Changed += UpdateEditor;
            row.RecordingChanged += OnRecordingChanged;
            _rows.Add(row);
            (action == Global ? GlobalRows : LauncherRows).Children.Add(row);
        }

        RefreshLocalizedText();
    }

    internal bool IsRecording => _rows.Any(row => row.IsRecording);

    internal void Initialize(ISettingsPageHost host) => _host = host;

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        GlobalHotkeyEnabledToggle.IsChecked = snapshot.Settings.GlobalHotkeyEnabled;
        _committed = Resolve(snapshot.Settings);
        SetDraft(_committed);
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        GlobalHotkeyEnabled = GlobalHotkeyEnabledToggle.IsChecked == true,
        GlobalHotkeyGesture = _committed[Global].CanonicalString,
        LauncherShortcuts = _committed.Where(pair => pair.Key != Global && pair.Value != Defaults[pair.Key])
            .ToDictionary(pair => pair.Key, pair => pair.Value.CanonicalString),
    };

    internal void RefreshForDisplay()
    {
        _probes.Clear();
        UpdateEditor();
    }

    internal void RefreshLocalizedText()
    {
        FixedShortcuts.ItemsSource = new[]
        {
            Fixed("send", "Enter"),
            Fixed("openAgent", "Ctrl + Enter"),
            Fixed("newLine", "Shift + Enter"),
            Fixed("paste", "Ctrl + V / Shift + Insert"),
            Fixed("browse", "↑ / ↓"),
            Fixed("complete", "Tab / Enter"),
            Fixed("templateChips", "Alt + 1 / 2 / 3"),
            Fixed("dismiss", "Esc"),
            Fixed("inlineAction", "Enter"),
            Fixed("copyResult", "Ctrl + Shift + C"),
            Fixed("save", "Ctrl + S"),
        };
        foreach (var row in _rows)
        {
            row.RefreshReverseHint();
        }

        UpdateEditor();

        static object Fixed(string action, string gesture) => new { Label = Loc.Get($"Str_Shortcuts_{action}"), Gesture = gesture };
    }

    private void OnRecordingChanged(bool recording)
    {
        _host?.SetHotkeyPaused(recording);
        if (!recording)
        {
            RefreshForDisplay();
        }
    }

    private void SetDraft(IReadOnlyDictionary<string, GlobalHotkeySpec> bindings)
    {
        _updating = true;
        foreach (var row in _rows)
        {
            row.SetGesture(bindings[row.ActionId]);
        }

        _updating = false;
        UpdateEditor();
    }

    private void UpdateEditor()
    {
        if (_updating || _host is null)
        {
            return;
        }

        var draft = new Dictionary<string, GlobalHotkeySpec>();
        foreach (var row in _rows)
        {
            if (row.Gesture is { } gesture)
            {
                draft[row.ActionId] = gesture;
            }
        }

        var valid = true;
        var status = _host.GetHotkeyStatus();
        foreach (var row in _rows)
        {
            var action = row.ActionId;
            if (!draft.TryGetValue(action, out var gesture))
            {
                row.ShowFeedback(row.InvalidGestureMessage, true);
                valid = false;
                continue;
            }

            if (GetConflict(action, gesture, draft) is { } conflict)
            {
                row.ShowFeedback(HotkeyRecorderHelper.DescribeConflict(conflict), true);
                valid = false;
                continue;
            }

            string? warning = null;
            if (Visibility == Visibility.Visible &&
                (status.Status != HotkeyRegistrationStatusKind.Registered || gesture.CanonicalString != status.Gesture))
            {
                if (!_probes.TryGetValue(gesture, out var probe))
                {
                    _probes[gesture] = probe = GlobalHotkeyManager.Probe(gesture);
                }

                warning = probe switch
                {
                    HotkeyRegistrationStatusKind.Conflict => Loc.Get("Str_Shortcuts_Occupied"),
                    HotkeyRegistrationStatusKind.Failed => Loc.Get("Str_Shortcuts_Unknown"),
                    _ => null,
                };
            }

            row.ShowFeedback(warning, false);
        }

        var dirty = _rows.Any(row => row.Gesture != _committed[row.ActionId]);
        RevertButton.IsEnabled = dirty;
        SaveButton.IsEnabled = dirty && valid;
        ResetAllButton.IsEnabled = dirty || _committed.Any(pair => pair.Value != Defaults[pair.Key]);
        UpdateBadge(status, draft.GetValueOrDefault(Global));
    }

    private void UpdateBadge(HotkeyRegistrationResult status, GlobalHotkeySpec? draftGlobal)
    {
        StatusBadge.Visibility = status.IsEnabled && draftGlobal == _committed[Global]
            ? Visibility.Visible
            : Visibility.Collapsed;
        var registered = status.Status == HotkeyRegistrationStatusKind.Registered;
        StatusBadge.SetResourceReference(Border.BackgroundProperty, registered ? "SuccessBg" : "DangerBg");
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, registered ? "SuccessFg" : "DangerFg");
        StatusText.Text = Loc.Get(status.Status switch
        {
            HotkeyRegistrationStatusKind.Registered => "Str_Settings_General_Hotkey_BadgeActive",
            HotkeyRegistrationStatusKind.Conflict => "Str_Settings_General_Hotkey_BadgeConflict",
            _ => "Str_Settings_General_Hotkey_BadgeFailed",
        });
    }

    private void OnGlobalToggleClick(object sender, RoutedEventArgs e)
    {
        var enabled = GlobalHotkeyEnabledToggle.IsChecked == true;
        if (enabled && GetConflict(Global, _committed[Global], _committed) is { } conflict)
        {
            GlobalHotkeyEnabledToggle.IsChecked = false;
            _host?.ShowStatus(HotkeyRecorderHelper.DescribeConflict(conflict), true);
            return;
        }

        if (!Persist())
        {
            GlobalHotkeyEnabledToggle.IsChecked = !enabled;
        }
    }

    private bool Persist()
    {
        if (_host is null || !_host.PersistSettings(Loc.Get("Str_Settings_Status_Saved")))
        {
            return false;
        }

        var status = _host.GetHotkeyStatus();
        if (status.IsEnabled && status.Status != HotkeyRegistrationStatusKind.Registered)
        {
            var key = status.Status == HotkeyRegistrationStatusKind.Conflict
                ? "Str_Settings_Status_HotkeyConflict"
                : "Str_Settings_Status_HotkeyFailed";
            _host.ShowStatus(Loc.Format(key, _committed[Global].DisplayString), true);
        }

        RefreshForDisplay();
        return true;
    }

    internal void TryHandleSaveShortcut()
    {
        if (!SaveButton.IsEnabled)
        {
            return;
        }

        var previous = _committed;
        _committed = _rows.ToDictionary(row => row.ActionId, row => row.Gesture!);
        if (!Persist())
        {
            _committed = previous;
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => TryHandleSaveShortcut();

    private void OnRevertClick(object sender, RoutedEventArgs e) => SetDraft(_committed);

    private void OnResetAllClick(object sender, RoutedEventArgs e) =>
        _host?.ShowConfirmModal(
            Loc.Get("Str_Shortcuts_ResetAll"),
            Loc.Get("Str_Shortcuts_ResetMessage"),
            Loc.Get("Str_Onboarding_Step2_HotkeyResetDefault"),
            onConfirm: () =>
            {
                SetDraft(Defaults);
                TryHandleSaveShortcut();
            });
}
