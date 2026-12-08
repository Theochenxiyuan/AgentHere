using System.IO;
using AgentHere.Core.History;

namespace AgentHere.Desktop.Shell;

/// <summary>
/// Single in-memory copy of <c>prompt-history.json</c> shared by the launcher and the settings window, together with the
/// saved one-shot results in <see cref="PromptHistoryOutputFiles.DirectoryName"/> beside it.
/// All members must be called on the UI thread; <see cref="Changed"/> fires after every mutation.
/// </summary>
internal sealed class PromptHistoryStore
{
    private const string ErrorLogFileName = "prompt-history-error.log";

    // Results of recently deleted entries stay in memory so an undo can write them back after the file is gone.
    private const int MaxUndoOutputs = 3;

    private readonly PromptHistoryFile _file;
    private readonly PromptHistoryOutputFiles _outputs;
    private readonly List<KeyValuePair<string, string>> _removedOutputs = [];
    private IReadOnlyList<PromptHistoryEntry> _entries;

    public PromptHistoryStore(string? filePath = null)
    {
        _file = new PromptHistoryFile(filePath ?? PromptHistoryFile.GetDefaultPath());
        _outputs = new PromptHistoryOutputFiles(Path.Combine(
            Path.GetDirectoryName(_file.FilePath) ?? string.Empty,
            PromptHistoryOutputFiles.DirectoryName));
        var loaded = _file.Load();
        _entries = loaded.Entries;
        if (loaded.Error is not null)
        {
            AppLogStore.WriteLog(ErrorLogFileName, loaded.Error);
        }
        else
        {
            SweepOutputs();
        }
    }

    public event Action? Changed;

    public IReadOnlyList<PromptHistoryEntry> Entries => _entries;

    public PromptHistoryEntry? Find(string id) =>
        _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    /// <summary>Reads the saved one-shot result of an entry; null when none was saved or the file is gone.</summary>
    public string? ReadOutput(PromptHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Output is null ? null : _outputs.TryRead(entry.Id);
    }

    public void PruneExpired(string? retention)
    {
        var pruned = PromptHistoryOperations.PruneExpired(_entries, retention, DateTimeOffset.Now);
        if (!ReferenceEquals(pruned, _entries))
        {
            _entries = pruned;
            Commit();
        }
    }

    /// <param name="outputText">Saved as the entry's result when <paramref name="launch"/> carries an <see cref="PromptHistoryEntry.Output"/>.</param>
    public PromptHistoryEntry? Record(PromptHistoryEntry launch, string? retention = null, string? outputText = null)
    {
        var now = DateTimeOffset.Now;
        var pruned = PromptHistoryOperations.PruneExpired(_entries, retention, now);
        var next = PromptHistoryOperations.Record(pruned, launch, now, out var recorded);
        if (recorded?.Output is not null &&
            (string.IsNullOrWhiteSpace(outputText) || !TryWriteOutput(recorded.Id, outputText)))
        {
            var withoutOutput = recorded with { Output = null };
            var original = recorded;
            next = next.Select(e => ReferenceEquals(e, original) ? withoutOutput : e).ToArray();
            recorded = withoutOutput;
        }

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
            KeepOutputForUndo(removed);
            Commit();
        }

        return removed;
    }

    public void Restore(PromptHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var restoredEntry = entry.Output is null ? entry : RestoreOutput(entry);
        var restored = PromptHistoryOperations.Restore(_entries, restoredEntry);
        if (!ReferenceEquals(restored, _entries))
        {
            _entries = restored;
            Commit();
        }
    }

    public void Clear()
    {
        _removedOutputs.Clear();
        if (_entries.Count == 0)
        {
            return;
        }

        _entries = [];
        Commit();
    }

    private void KeepOutputForUndo(PromptHistoryEntry removed)
    {
        if (removed.Output is null || _outputs.TryRead(removed.Id) is not { } text)
        {
            return;
        }

        _removedOutputs.RemoveAll(pair => string.Equals(pair.Key, removed.Id, StringComparison.Ordinal));
        _removedOutputs.Add(new KeyValuePair<string, string>(removed.Id, text));
        if (_removedOutputs.Count > MaxUndoOutputs)
        {
            _removedOutputs.RemoveRange(0, _removedOutputs.Count - MaxUndoOutputs);
        }
    }

    private PromptHistoryEntry RestoreOutput(PromptHistoryEntry entry)
    {
        var index = _removedOutputs.FindIndex(pair => string.Equals(pair.Key, entry.Id, StringComparison.Ordinal));
        if (index < 0)
        {
            return entry with { Output = null };
        }

        var text = _removedOutputs[index].Value;
        _removedOutputs.RemoveAt(index);
        return TryWriteOutput(entry.Id, text) ? entry : entry with { Output = null };
    }

    private bool TryWriteOutput(string id, string text)
    {
        try
        {
            _outputs.Write(id, text);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLogStore.WriteLog(ErrorLogFileName, $"Failed to write the result of history entry {id} to {_outputs.DirectoryPath}: {exception}");
            return false;
        }
    }

    /// <summary>Deletes saved results whose entry was removed, expired, trimmed, or never written to the history file.</summary>
    private void SweepOutputs()
    {
        try
        {
            var failures = _outputs.DeleteAllExcept(_entries.Where(e => e.Output is not null).Select(e => e.Id));
            foreach (var failure in failures)
            {
                AppLogStore.WriteLog(ErrorLogFileName, failure);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.WriteLog(ErrorLogFileName, $"Failed to clean up {_outputs.DirectoryPath}: {exception}");
        }
    }

    private void Commit()
    {
        try
        {
            _file.Save(_entries);
            SweepOutputs();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.WriteLog(ErrorLogFileName, $"Failed to write {_file.FilePath}: {exception}");
        }

        Changed?.Invoke();
    }
}
