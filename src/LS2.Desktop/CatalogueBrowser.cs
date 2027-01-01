using CommunityToolkit.Mvvm.ComponentModel;
using LS2.Core;
using LS2.Git;

namespace LS2.Desktop;

public sealed partial class Group(string name, string prefix) : ObservableObject
{
    public string Name { get; } = name;
    public string Prefix { get; } = prefix;
    public List<Group> Children { get; } = [];
    public List<string> Keys { get; } = [];

    [ObservableProperty] private int newCount;
    [ObservableProperty] private int changedCount;
    internal List<string> DeletedKeys { get; } = [];
    public int DeletedCount => DeletedKeys.Count;

    [ObservableProperty] private bool isExpanded = true;
    [ObservableProperty] private bool isDirty;
}

public sealed class StringRow(string code, string key, CatalogueBrowser browser) : ObservableObject
{
    public string Code { get; } = code;
    public string Key { get; } = key;
    private EditSession Session => browser.Session;
    private Wording Value => browser.WordingFor(Key);
    public bool IsDirty => Session.Drafts.ContainsKey(Key);
    private WordingChange? Change => browser.ChangeFor(Key);
    public bool IsDeleted => !Session.File.Catalogue.Entries.ContainsKey(Key);
    public bool IsNew => !IsDeleted && Change?.IsNew == true;
    public bool IsModified => !IsDeleted && ShowComparison;
    public bool ShowComparison => Change?.IsNew == false;
    public int EditorSpan => ShowComparison ? 1 : 2;
    public string WordingLabel => IsDeleted ? (IsDirty ? "Unsaved draft" : "Last commit") : "Current";
    public bool ShowWordingLabel => IsDeleted || ShowComparison;
    public string? PreviousText => Change?.PreviousText;
    public string Preview => Text.ReplaceLineEndings(" ");
    public string Timestamp => Session.File.Catalogue.Entries.TryGetValue(Key, out var entry)
        ? entry.Updated.UtcDateTime.ToString("dd MMM yyyy, HH:mm 'UTC'") : "Deleted on disk";

    public string Text
    {
        get => Value.Text;
        set => browser.Edit(this, Value with { Text = value ?? "" });
    }

    public string? Description
    {
        get => Value.Description;
        set => browser.Edit(this, Value with { Description = string.IsNullOrEmpty(value) ? null : value });
    }

    public void NotifyEdit()
    {
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(IsModified));
        OnPropertyChanged(nameof(IsDeleted));
        OnPropertyChanged(nameof(ShowComparison));
        OnPropertyChanged(nameof(WordingLabel));
        OnPropertyChanged(nameof(ShowWordingLabel));
        OnPropertyChanged(nameof(EditorSpan));
        OnPropertyChanged(nameof(PreviousText));
    }

    public void Refresh()
    {
        NotifyEdit();
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Timestamp));
    }
}

public partial class CatalogueBrowser : ObservableObject
{
    private readonly Dictionary<string, Group> groupsByPrefix = [];
    private HeadCatalogue? head;
    private bool readingHead;
    public bool CanCompare => head != null;
    public bool NoChanges => ChangesOnly && Groups[0].Keys.Count == 0 && Groups[0].DeletedCount == 0;
    [ObservableProperty] private bool changesOnly;
    [ObservableProperty] private string gitHint = "Checking for a Git repository…";
    public EditSession Session { get; }
    public string FileLabel => $"{Path.GetFileName(Session.File.Path)}   ·   {Session.File.Catalogue.Language}";
    public string Title => $"{(Session.IsDirty ? "* " : "")}{Path.GetFileName(Session.File.Path)} — LS2";
    public bool CanUndo => Session.CanUndo;
    public bool CanRedo => Session.CanRedo;
    public bool CanSave => Session.IsDirty && Problem == null;
    public bool HasSelection => SelectedRow != null;
    public bool HasProblem => Problem != null;
    public string Status => Session.Drafts.Count switch
    {
        0 => "No unsaved changes",
        1 => "1 unsaved entry",
        var count => $"{count} unsaved entries"
    };
    public event Action? DraftsChanged;

    [ObservableProperty] private IReadOnlyList<Group> groups = [];
    [ObservableProperty] private Group? selectedGroup;
    [ObservableProperty] private StringRow? selectedRow;
    [ObservableProperty] private IReadOnlyList<StringRow> rows = [];
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string? problem;
    private string? diskError;

    public CatalogueBrowser(EditSession session)
    {
        Session = session;
        RebuildTree();
        UpdateState();
    }

    partial void OnSelectedGroupChanged(Group? value) => RefreshRows();
    partial void OnQueryChanged(string value) => RefreshRows();
    partial void OnChangesOnlyChanged(bool value)
    {
        RebuildTree(selectFirst: true);
        UpdateState();
    }

    private Entry? DeletedEntry(string key) => Session.File.Catalogue.Entries.ContainsKey(key)
        ? null : head?.Catalogue?.Entries.GetValueOrDefault(key);

    internal Wording WordingFor(string key) =>
        !Session.Drafts.ContainsKey(key) && DeletedEntry(key) is { } deleted
            ? deleted.Wording : Session.Get(key);

    public WordingChange? ChangeFor(string key) => CatalogueChanges.Compare(head, key, WordingFor(key).Text);

    public async Task RefreshHeadAsync()
    {
        if (readingHead) return;
        readingHead = true;
        HeadCatalogue? next = null;
        try
        {
            next = await Task.Run(() => HeadCatalogue.ReadAsync(Session.File.Path, head));
            GitHint = next == null ? "This catalogue is outside a Git worktree."
                : next.Catalogue == null ? "This catalogue has not been committed yet."
                : "Compare current wording with the last commit, including unsaved edits.";
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or UnauthorizedAccessException)
        {
            GitHint = $"Git comparison unavailable. {ex.Message}";
        }
        finally { readingHead = false; }
        if (ReferenceEquals(head, next)) return;
        head = next;
        OnPropertyChanged(nameof(CanCompare));
        if (head == null) ChangesOnly = false;
        // A new commit can replace the wording of an already deleted key.
        RefreshComparison(external: Groups[0].DeletedCount > 0);
        UpdateState();
    }

    // Session.Keys includes drafts for removed entries. Show each such key only once.
    private IEnumerable<string> VisibleKeys => Session.Keys.Where(key =>
        DeletedEntry(key) == null && (!ChangesOnly || ChangeFor(key) != null));

    private IEnumerable<string> DeletedKeys => head?.Catalogue?.Entries.Keys
        .Where(key => !Session.File.Catalogue.Entries.ContainsKey(key)) ?? [];

    private void RefreshComparison(bool external = false)
    {
        if (!Groups[0].Keys.SequenceEqual(VisibleKeys) || !Groups[0].DeletedKeys.SequenceEqual(DeletedKeys))
        {
            RebuildTree();
            return;
        }
        RefreshCounts();
        if (external) RefreshRows(external: true);
        else foreach (var row in Rows) row.NotifyEdit();
    }

    private void RefreshCounts()
    {
        foreach (var group in groupsByPrefix.Values)
        {
            int added = 0, changed = 0;
            foreach (var key in group.Keys)
            {
                if (head == null || !Session.File.Catalogue.Entries.ContainsKey(key)) continue;
                if (ChangeFor(key) is not { } change) continue;
                if (change.IsNew) added++;
                else changed++;
            }
            group.NewCount = added;
            group.ChangedCount = changed;
        }
    }

    partial void OnSelectedRowChanged(StringRow? value)
    {
        Session.EndTyping();
        OnPropertyChanged(nameof(HasSelection));
    }

    private void RebuildTree(bool selectFirst = false)
    {
        var selected = SelectedGroup?.Prefix ?? "";
        var previous = SelectedRow?.Key;
        var collapsed = groupsByPrefix.Values.Where(g => !g.IsExpanded).Select(g => g.Prefix).ToHashSet();
        groupsByPrefix.Clear();
        var root = new Group(ChangesOnly ? "Changes" : "All strings", "") { IsExpanded = !collapsed.Contains("") };
        groupsByPrefix.Add("", root);
        IEnumerable<Group> Ancestors(string key)
        {
            var parent = root;
            yield return root;
            foreach (string part in key.Split('.')[..^1])
            {
                string path = parent.Prefix + part + ".";
                if (!groupsByPrefix.TryGetValue(path, out var group))
                {
                    group = new Group(part, path) { IsExpanded = !collapsed.Contains(path) };
                    groupsByPrefix.Add(path, group);
                    parent.Children.Add(group);
                }
                yield return group;
                parent = group;
            }
        }

        foreach (var key in VisibleKeys)
            foreach (var group in Ancestors(key)) group.Keys.Add(key);
        foreach (var key in DeletedKeys)
            foreach (var group in Ancestors(key)) group.DeletedKeys.Add(key);
        RefreshCounts();
        Groups = [root];
        SelectedGroup = groupsByPrefix.GetValueOrDefault(selected, root);
        // A commit or external edit can remove the focused row while the author is
        // typing. Only an explicit filter toggle may redirect selection to another key.
        if (previous != null)
        {
            var same = Rows.FirstOrDefault(r => r.Key == previous);
            if (same != null || !selectFirst) SelectedRow = same;
        }
        OnPropertyChanged(nameof(NoChanges));
    }

    private void RefreshRows(bool external = false)
    {
        var group = string.IsNullOrWhiteSpace(Query) ? SelectedGroup ?? Groups[0] : Groups[0];
        var previous = SelectedRow?.Key;
        var keys = group.Keys.Concat(group.DeletedKeys)
            .Where(key => string.IsNullOrWhiteSpace(Query)
                || key.Contains(Query, StringComparison.OrdinalIgnoreCase)
                || WordingFor(key).Text.Contains(Query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (external && keys.SequenceEqual(Rows.Select(row => row.Key)))
        {
            foreach (var row in Rows) row.Refresh();
            return;
        }
        var matches = keys.Select(key => new StringRow(key[group.Prefix.Length..], key, this)).ToList();
        Rows = matches;
        SelectedRow = matches.FirstOrDefault(row => row.Key == previous)
            ?? (external && previous != null ? null : matches.FirstOrDefault());
    }

    public void Edit(StringRow row, Wording value)
    {
        if (row.IsDeleted || Session.Get(row.Key) == value) return;
        var wasModified = row.IsModified;
        Session.Edit(row.Key, value);
        row.NotifyEdit();
        if (ChangesOnly && ChangeFor(row.Key) == null) RebuildTree();
        else if (wasModified != row.IsModified && Session.File.Catalogue.Entries.ContainsKey(row.Key))
        {
            // Typing changes only this key's ancestors, and only on crossing the HEAD value.
            foreach (var group in groupsByPrefix.Values)
                if (row.Key.StartsWith(group.Prefix, StringComparison.Ordinal))
                    group.ChangedCount += wasModified ? -1 : 1;
        }
        UpdateState();
        DraftsChanged?.Invoke();
    }

    public void ApplyHistory(bool redo)
    {
        var key = redo ? Session.Redo() : Session.Undo();
        if (key == null) return;
        if (ChangesOnly) RefreshComparison();
        else RefreshCounts();
        if ((!ChangesOnly || ChangeFor(key) != null) && Rows.All(r => r.Key != key))
        {
            Query = "";
            SelectedGroup = Groups[0];
        }
        SelectedRow = Rows.FirstOrDefault(r => r.Key == key);
        SelectedRow?.Refresh();
        UpdateState();
        DraftsChanged?.Invoke();
    }

    private string? FindProblem()
    {
        if (diskError != null) return diskError;
        var conflicts = Session.Drafts.Keys.Where(Session.HasConflict).ToArray();
        if (conflicts.Length > 0)
            return $"Changed on disk: {string.Join(", ", conflicts)}. Copy your edits before reloading.";
        try
        {
            foreach (var (key, draft) in Session.Drafts)
                Parameters.Parse(key, draft.Value.Text);
        }
        catch (FormatException ex) { return ex.Message; }
        return null;
    }

    private void UpdateState()
    {
        Problem = FindProblem();
        foreach (var group in groupsByPrefix.Values)
            group.IsDirty = Session.Drafts.Keys.Any(key => key.StartsWith(group.Prefix, StringComparison.Ordinal));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasProblem));
    }

    public bool Synchronize(bool save = false)
    {
        var before = Session.File;
        diskError = null;
        try
        {
            if (save) Session.Save();
            else Session.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            // A draft validation error clears as soon as the author corrects the wording.
            if (ex is not FormatException || FindProblem() == null)
                diskError = ex.Message;
        }
        if (before != Session.File)
        {
            OnPropertyChanged(nameof(FileLabel));
            RefreshComparison(external: true);
            DraftsChanged?.Invoke();
        }
        UpdateState();
        return !HasProblem && (!save || !Session.IsDirty);
    }
}
