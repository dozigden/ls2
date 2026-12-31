using LS2.Core;

namespace LS2.Git;

public sealed record WordingChange(string? PreviousText)
{
    public bool IsNew => PreviousText is null;
}

public static class CatalogueChanges
{
    // Inspect drafts directly. An unfinished placeholder need not parse to show a difference.
    public static WordingChange? Compare(HeadCatalogue? head, string key, string text)
    {
        if (head == null) return null;
        var previous = head.Catalogue?.Entries.GetValueOrDefault(key)?.Wording.Text;
        return previous == text ? null : new WordingChange(previous);
    }
}
