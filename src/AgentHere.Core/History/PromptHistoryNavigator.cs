namespace AgentHere.Core.History;

/// <summary>
/// Terminal-style ↑ / ↓ recall over prompt history. The text in the input box before browsing starts is kept as
/// the draft and comes back when moving past the newest entry.
/// </summary>
public sealed class PromptHistoryNavigator
{
    private IReadOnlyList<string> _snapshot = [];
    private string _draft = string.Empty;
    private int _index = -1;

    public bool IsBrowsing => _index >= 0;

    /// <summary>Returns the text to show, or <c>null</c> when there is nothing older to move to.</summary>
    public string? MoveOlder(string currentText, IReadOnlyList<string> promptsNewestFirst)
    {
        ArgumentNullException.ThrowIfNull(promptsNewestFirst);

        if (!IsBrowsing)
        {
            var snapshot = promptsNewestFirst
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (snapshot.Length == 0)
            {
                return null;
            }

            _snapshot = snapshot;
            _draft = currentText ?? string.Empty;
            _index = 0;
            return _snapshot[0];
        }

        if (_index >= _snapshot.Count - 1)
        {
            return null;
        }

        _index++;
        return _snapshot[_index];
    }

    /// <summary>Returns the text to show, the restored draft when leaving browsing, or <c>null</c> when not browsing.</summary>
    public string? MoveNewer()
    {
        if (!IsBrowsing)
        {
            return null;
        }

        if (_index == 0)
        {
            var draft = _draft;
            Reset();
            return draft;
        }

        _index--;
        return _snapshot[_index];
    }

    public void Reset()
    {
        _snapshot = [];
        _draft = string.Empty;
        _index = -1;
    }
}
