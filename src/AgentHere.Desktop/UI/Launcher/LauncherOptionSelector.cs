using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace AgentHere.Desktop.UI.Launcher;

internal sealed class LauncherOptionSelector<TOption>
{
    private readonly System.Windows.Controls.Button _triggerButton;
    private readonly LauncherPopupCoordinator.PopupHandle _popupHandle;
    private readonly bool _hideWhenUnavailable;
    private readonly Func<TOption, string> _getOptionId;
    private readonly Func<TOption, bool> _isOptionSelected;
    private readonly Func<IReadOnlyList<TOption>?> _buildOptions;
    private readonly Action<IReadOnlyList<TOption>> _updateTriggerVisuals;
    private readonly Func<string, bool> _tryCommitSelection;
    private readonly Action<string> _onSelectionCommitted;
    private readonly Action _afterOptionClick;

    public LauncherOptionSelector(
        System.Windows.Controls.Button triggerButton,
        ItemsControl itemsControl,
        LauncherPopupCoordinator.PopupHandle popupHandle,
        bool hideWhenUnavailable,
        Func<TOption, string> getOptionId,
        Func<TOption, bool> isOptionSelected,
        Func<IReadOnlyList<TOption>?> buildOptions,
        Action<IReadOnlyList<TOption>> updateTriggerVisuals,
        Func<string, bool> tryCommitSelection,
        Action<string> onSelectionCommitted,
        Action afterOptionClick)
    {
        _triggerButton = triggerButton;
        _popupHandle = popupHandle;
        // Repeated clicks on a dropdown trigger alternate open and close, so the global repeat guard must not drop them.
        ClickGuard.SetAllowRapidClicks(triggerButton, true);
        _hideWhenUnavailable = hideWhenUnavailable;
        _getOptionId = getOptionId;
        _isOptionSelected = isOptionSelected;
        _buildOptions = buildOptions;
        _updateTriggerVisuals = updateTriggerVisuals;
        _tryCommitSelection = tryCommitSelection;
        _onSelectionCommitted = onSelectionCommitted;
        _afterOptionClick = afterOptionClick;

        itemsControl.ItemsSource = Options;
    }

    public ObservableCollection<TOption> Options { get; } = [];

    public bool IsVisible => _triggerButton.Visibility == Visibility.Visible;

    public void Rebuild()
    {
        Options.Clear();
        var built = _buildOptions();

        if (_hideWhenUnavailable)
        {
            var show = built is not null;
            _triggerButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show)
            {
                _popupHandle.Close();
                return;
            }
        }

        if (built is not null)
        {
            foreach (var item in built)
            {
                Options.Add(item);
            }
        }

        _updateTriggerVisuals(Options);
    }

    public void Select(string optionId)
    {
        if (!_tryCommitSelection(optionId))
        {
            return;
        }

        _onSelectionCommitted(optionId);
    }

    public void Cycle(int delta)
    {
        if (Options.Count <= 1)
        {
            return;
        }

        var currentIndex = -1;
        for (var i = 0; i < Options.Count; i++)
        {
            if (_isOptionSelected(Options[i]))
            {
                currentIndex = i;
                break;
            }
        }

        var nextIndex = ((currentIndex < 0 ? 0 : currentIndex) + delta + Options.Count) % Options.Count;
        Select(_getOptionId(Options[nextIndex]));
    }

    public void HandleTriggerClick() => _popupHandle.Toggle();

    public void HandleOptionClick(object sender)
    {
        _popupHandle.Close();
        if (sender is System.Windows.Controls.Button { Tag: string optionId })
        {
            Select(optionId);
        }

        _afterOptionClick();
    }
}
