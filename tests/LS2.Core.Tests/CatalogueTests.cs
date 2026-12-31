using LS2.Core;

namespace LS2.Core.Tests;

public class CatalogueTests
{
    private static string Example => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"));
    private const string Leaf = """{"text":"Hello","updated":"2026-01-01T00:00:00Z"}""";
    private static string Wrap(string group) => """{"format":1,"language":"en-GB","strings":""" + group + "}";

    [Test]
    public void ExampleRoundTripsWithItsOrderFormattingAndUnicode()
    {
        var catalogue = Catalogue.Parse(Example);
        Assert.That(catalogue.Language, Is.EqualTo("en-GB"));
        Assert.That(catalogue.Entries.Keys, Is.EqualTo(new[] {
            "wizard.greeting", "wizard.worker_lesson.upside_down", "wizard.worker_lesson.try_again",
            "inventory.received", "inventory.full"
        }));
        Assert.That(catalogue.Entries["wizard.greeting"].Wording.Text, Does.Contain("\n\nLet’s"));
        Assert.That(catalogue.ToJson(), Is.EqualTo(Example));
    }

    [Test]
    public void AllowsTextAsAGroupOrKeyAndPreservesEmptyGroups()
    {
        var catalogue = Catalogue.Parse(Wrap("{\"empty\":{},\"text\":{\"text\":" + Leaf + "},\"hello\":" + Leaf + "}"));
        Assert.That(catalogue.Entries.Keys, Is.EqualTo(new[] { "text.text", "hello" }));
        Assert.That(catalogue.ToJson(), Does.Contain("\"empty\": {}"));
    }

    [TestCase("{}")]
    [TestCase("null")]
    [TestCase("{")]
    [TestCase("""{"format":2,"language":"en","strings":{}}""")]
    [TestCase("""{"format":1,"language":"","strings":{}}""")]
    [TestCase("""{"format":1,"language":"en","strings":[]}""")]
    public void InvalidDocumentsAreRejected(string json) =>
        Assert.Throws<FormatException>(() => Catalogue.Parse(json));

    [TestCase("""{"a.b":{}}""")]
    [TestCase("""{"a":{"text":"\ud800","updated":"2026-01-01T00:00:00Z"}}""")]
    [TestCase("""{"a":{"text":"\ude31","updated":"2026-01-01T00:00:00Z"}}""")]
    [TestCase("""{"":{}}""")]
    [TestCase("""{"a":{},"a":{}}""")]
    [TestCase("""{"a":{"text":"first","text":"second","updated":"2026-01-01T01:30:00Z"}}""")]
    [TestCase("""{"a":{"text":"missing timestamp"}}""")]
    [TestCase("""{"a":{"text":"hello","updated":"2026-01-01T00:00:00"}}""")]
    [TestCase("""{"a":{"text":"hello","updated":"2026-01-01T00:00:00+02:00"}}""")]
    [TestCase("""{"a":{"text":"hello","updated":"2026-01-01T00:00:00Z","nested":{}}}""")]
    [TestCase("""{"a":{"text":42,"updated":"2026-01-01T00:00:00Z"}}""")]
    [TestCase("""{"a":{"text":"hello","updated":"2026-01-01T00:00:00Z","description":false}}""")]
    public void InvalidGroupsAreRejected(string group) =>
        Assert.Throws<FormatException>(() => Catalogue.Parse(Wrap(group)));

    [Test]
    public void OnlyChangedWordingIsStampedAndTheOriginalRemainsUnmodified()
    {
        var before = Catalogue.Parse(Example);
        var now = new DateTimeOffset(2026, 12, 31, 20, 0, 0, TimeSpan.FromHours(2));
        var after = before.WithEdits(new Dictionary<string, Wording>
        {
            ["wizard.greeting"] = new("  **Welcome**\n\nBonjour…  "),
            ["inventory.full"] = before.Entries["inventory.full"].Wording with { Description = "A thought" },
            ["inventory.received"] = before.Entries["inventory.received"].Wording with { Description = null }
        }, now);
        var saved = Catalogue.Parse(after.ToJson());
        Assert.That(saved.Entries["wizard.greeting"].Updated, Is.EqualTo(now.ToUniversalTime()));
        Assert.That(saved.Entries["wizard.greeting"].Updated.Offset, Is.EqualTo(TimeSpan.Zero));
        Assert.That(saved.Entries["wizard.greeting"].Wording.Text, Is.EqualTo("  **Welcome**\n\nBonjour…  "));
        Assert.That(saved.Entries["inventory.full"].Wording.Description, Is.EqualTo("A thought"));
        Assert.That(saved.Entries["inventory.received"].Wording.Description, Is.Null);
        foreach (var key in before.Entries.Keys.Where(k => k != "wizard.greeting"))
            Assert.That(saved.Entries[key].Updated, Is.EqualTo(before.Entries[key].Updated));
        Assert.That(before.ToJson(), Is.EqualTo(Example));
    }

    [Test]
    public void RepeatedAndEscapedPlaceholders()
    {
        var types = Parameters.Parse("inventory.received", "{{literal}} {item} {count:int} {item:string} {count:int}");
        Assert.That(types.Count, Is.EqualTo(2));
        Assert.That(types["item"], Is.EqualTo(ParameterType.String));
        Assert.That(types["count"], Is.EqualTo(ParameterType.Int));
    }

    [TestCase("{name} {name:int}")]
    [TestCase("{count:int:00}")]
    [TestCase("{n:float}")]
    [TestCase("{0}")]
    [TestCase("{}")]
    [TestCase("unfinished {name")]
    [TestCase("a stray }")]
    public void InvalidPlaceholdersIdentifyTheKey(string text)
    {
        var error = Assert.Throws<FormatException>(() => Parameters.Parse("items.first", text));
        Assert.That(error!.Message, Does.Contain("items.first"));
    }
}
