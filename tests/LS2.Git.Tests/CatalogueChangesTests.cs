using LS2.Core;

namespace LS2.Git.Tests;

public class CatalogueChangesTests
{
    [Test]
    public void ShowsOnlyNewAndRewordedEntriesInCurrentOrder()
    {
        var original = Catalogue.Parse("""
            {"format": 1, "language": "en", "strings": {
              "removed": {"text":"Gone","updated":"2026-01-01T00:00:00Z"},
              "untouched": {"text":"Hello","updated":"2026-01-01T00:00:00Z"},
              "edited": {"text":"Old","updated":"2026-01-01T00:00:00Z"}
            }}
            """);
        var current = Catalogue.Parse("""
            {"format": 1, "language": "en", "strings": {
              "added": {"text":"New","updated":"2026-12-31T00:00:00Z"},
              "edited": {"text":"Revised","updated":"2026-12-31T00:00:00Z"},
              "untouched": {"text":"Hello","description":"Context","updated":"2026-12-31T00:00:00Z"}
            }}
            """);
        var head = new HeadCatalogue("test", original);
        var changes = current.Entries.Values
            .Select(entry => (entry.Key, Change: CatalogueChanges.Compare(head, entry.Key, entry.Wording.Text)))
            .Where(item => item.Change != null).ToList();
        Assert.That(changes.Select(change => change.Key), Is.EqualTo(new[] { "added", "edited" }));
        Assert.That(changes[0].Change!.IsNew, Is.True);
        Assert.That(changes[1].Change!.PreviousText, Is.EqualTo("Old"));
    }
}
