namespace LS2.Core;

public sealed record Draft(Wording Original, Wording Value);

public sealed class EditSession
{
    private sealed record Change(string Key, Wording Before, Wording After, bool Description);
    private readonly TimeProvider time;
    private readonly List<Change> undo = [];
    private readonly List<Change> redo = [];
    private readonly Dictionary<string, Draft> drafts = new(StringComparer.Ordinal);
    private long? lastInput;

    public EditSession(CatalogueFile file, TimeProvider? clock = null)
    {
        File = file;
        time = clock ?? TimeProvider.System;
        Drafts = drafts.AsReadOnly();
    }

    public CatalogueFile File { get; private set; }
    public IReadOnlyDictionary<string, Draft> Drafts { get; }
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public bool IsDirty => drafts.Count > 0;
    public IEnumerable<string> Keys => File.Catalogue.Entries.Keys.Concat(
        drafts.Keys.Where(key => !File.Catalogue.Entries.ContainsKey(key)));

    public Wording Get(string key) => drafts.TryGetValue(key, out var draft)
        ? draft.Value : File.Catalogue.Entries[key].Wording;

    public bool HasConflict(string key) => drafts.TryGetValue(key, out var draft)
        && (!File.Catalogue.Entries.TryGetValue(key, out var entry) || entry.Wording != draft.Original);

    public void EndTyping() => lastInput = null;

    public void Edit(string key, Wording value)
    {
        var before = Get(key);
        if (before == value) return;
        var change = new Change(key, before, value, before.Text == value.Text);
        long now = time.GetTimestamp();
        if (lastInput is long previous && time.GetElapsedTime(previous, now) < TimeSpan.FromMilliseconds(800)
            && undo.Count > 0 && undo[^1].Key == key && undo[^1].Description == change.Description)
        {
            change = change with { Before = undo[^1].Before };
            undo.RemoveAt(undo.Count - 1);
        }
        if (change.Before != value) undo.Add(change);
        lastInput = change.Before == value ? null : now;
        redo.Clear();
        SetDraft(key, value);
    }

    private void SetDraft(string key, Wording value)
    {
        File.Catalogue.Entries.TryGetValue(key, out var entry);
        if (entry?.Wording == value)
            drafts.Remove(key);
        else
            drafts[key] = new Draft(drafts.TryGetValue(key, out var existing)
                ? existing.Original : entry!.Wording, value);
    }

    public string? Undo() => ApplyHistory(undo, redo, true);
    public string? Redo() => ApplyHistory(redo, undo, false);

    private string? ApplyHistory(List<Change> from, List<Change> to, bool reverse)
    {
        EndTyping();
        if (from.Count == 0) return null;
        var change = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(change);
        SetDraft(change.Key, reverse ? change.Before : change.After);
        return change.Key;
    }

    public void Restore(IReadOnlyDictionary<string, Draft> recovery)
    {
        if (IsDirty || CanUndo || CanRedo)
            throw new InvalidOperationException("Recovery requires a fresh session.");
        foreach (var (key, draft) in recovery)
            if (!File.Catalogue.Entries.TryGetValue(key, out var entry) || entry.Wording != draft.Value)
                drafts.Add(key, draft);
    }

    public bool Refresh()
    {
        var latest = File.Refresh();
        if (latest == File) return false;

        // Undo must never replay an older version of a key changed by another writer.
        bool Stale(Change change) =>
            !latest.Catalogue.Entries.TryGetValue(change.Key, out var next) ||
            !File.Catalogue.Entries.TryGetValue(change.Key, out var old) ||
            next.Wording != old.Wording;
        undo.RemoveAll(Stale);
        redo.RemoveAll(Stale);
        foreach (var (key, draft) in drafts)
            if (latest.Catalogue.Entries.TryGetValue(key, out var entry) && entry.Wording == draft.Value)
                drafts.Remove(key);

        File = latest;
        EndTyping();
        return true;
    }

    public void Save()
    {
        EndTyping();
        File = File.WithSaveLock(() =>
        {
            // A preceding writer may have committed independent edits while we waited.
            Refresh();
            if (drafts.Keys.FirstOrDefault(HasConflict) is { } conflict)
                throw new IOException($"External edit to {conflict}. Keep a copy of your draft before reloading.");
            return File.SaveLocked(drafts.ToDictionary(pair => pair.Key, pair => pair.Value.Value), time);
        });
        drafts.Clear();
    }
}
