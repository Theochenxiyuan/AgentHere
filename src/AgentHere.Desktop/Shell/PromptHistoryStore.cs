using System.IO;
using AgentHere.Core.History;

namespace AgentHere.Desktop.Shell;

/// <summary>
/// Single in-memory copy of <c>prompt-history.json</c> shared by the launcher and the settings window.
/// All members must be called on the UI thread; <see cref="Changed"/> fires after every mutation.
/// </summary>
internal sealed class PromptHistoryStore
{
    private const string ErrorLogFileName = "prompt-history-error.log";

    private readonly PromptHistoryFile _file;
    private IReadOnlyList<PromptHistoryEntry> _entries;

    public PromptHistoryStore(string? filePath = null)
    {
        _file = new PromptHistoryFile(filePath ?? PromptHistoryFile.GetDefaultPath());
        var loaded = _file.Load();
        _entries = loaded.Entries;
        if (loaded.Error is not null)
        {
            AppLogStore.WriteLog(ErrorLogFileName, loaded.Error);
        }
    }

    public event Action? Changed;

    public IReadOnlyList<PromptHistoryEntry> Entries => _entries;

    public PromptHistoryEntry? Find(string id) =>
        _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    public void PruneExpired(string? retention)
    {
        var pruned = PromptHistoryOperations.PruneExpired(_entries, retention, DateTimeOffset.Now);
        if (!ReferenceEquals(pruned, _entries))
        {
            _entries = pruned;
            Commit();
        }
    }

    public PromptHistoryEntry? Record(PromptHistoryEntry launch, string? retention = null)
    {
        var now = DateTimeOffset.Now;
        var pruned = PromptHistoryOperations.PruneExpired(_entries, retention, now);
        var next = PromptHistoryOperations.Record(pruned, launch, now, out var recorded);
        if (recorded is not null || !ReferenceEquals(pruned, _entries))
        {
            _entries = next;
            Commit();
        }

        return recorded;
    }

    public PromptHistoryEntry? Remove(string id)
    {
        _entries = PromptHistoryOperations.Remove(_entries, id, out var removed);
        if (removed is not null)
        {
            Commit();
        }

        return removed;
    }

    public void Restore(PromptHistoryEntry entry)
    {
        var restored = PromptHistoryOperations.Restore(_entries, entry);
        if (!ReferenceEquals(restored, _entries))
        {
            _entries = restored;
            Commit();
        }
    }

    public void Clear()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        _entries = [];
        Commit();
    }

    private void Commit()
    {
        try
        {
            _file.Save(_entries);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.WriteLog(ErrorLogFileName, $"Failed to write {_file.FilePath}: {exception}");
        }

        Changed?.Invoke();
    }
}
