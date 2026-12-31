namespace LS2.Core.Tests;

public class CatalogueFileTests
{
    private DirectoryInfo directory = null!;
    private string path = null!;
    private CatalogueFile snapshot = null!;
    private const string Key = "wizard.greeting";

    [SetUp]
    public void OpenExample()
    {
        directory = Directory.CreateTempSubdirectory("ls2-");
        path = Path.Combine(directory.FullName, "catalogue.json");
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"), path);
        snapshot = CatalogueFile.Open(path);
    }

    [TearDown]
    public void CleanUp() => directory.Delete(true);

    [Test]
    public void SavesAndReopensTwoSuccessiveEdits()
    {
        var next = snapshot.Save(new Dictionary<string, Wording> { [Key] = new("Hello\n\n{name}") });
        Assert.That(CatalogueFile.Open(path).Catalogue.Entries[Key].Wording.Text, Is.EqualTo("Hello\n\n{name}"));
        next.Save(new Dictionary<string, Wording> { [Key] = new("Hello, stranger.") });
        Assert.That(CatalogueFile.Open(path).Catalogue.Entries[Key].Wording.Text, Is.EqualTo("Hello, stranger."));
        Assert.That(directory.GetFiles(), Has.Length.EqualTo(1));
    }

    [Test]
    public void SavingThroughAChainOfLinksUpdatesTheTargetAndKeepsTheLinks()
    {
        var alias = Path.Combine(directory.FullName, "alias.json");
        var nested = Path.Combine(directory.FullName, "nested.json");
        try
        {
            File.CreateSymbolicLink(alias, Path.GetFileName(path));
            File.CreateSymbolicLink(nested, alias);
        }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Creating symlinks requires Developer Mode or the create symbolic links privilege.");
        }

        var opened = CatalogueFile.Open(nested);
        Assert.That(opened.Path, Is.EqualTo(snapshot.Path));
        opened.Save(new Dictionary<string, Wording> { [Key] = new("Via the link") });
        Assert.That(new FileInfo(alias).LinkTarget, Is.EqualTo(Path.GetFileName(path)));
        Assert.That(new FileInfo(nested).LinkTarget, Is.EqualTo(alias));
        Assert.That(snapshot.Refresh().Catalogue.Entries[Key].Wording.Text, Is.EqualTo("Via the link"));
    }

    [Test]
    public void NoOpSavePreservesNonCanonicalFormattingAndTimestamp()
    {
        var raw = " " + File.ReadAllText(path);
        File.WriteAllText(path, raw);
        var file = CatalogueFile.Open(path);
        var result = file.Save(new Dictionary<string, Wording> { [Key] = file.Catalogue.Entries[Key].Wording });
        Assert.That(result, Is.SameAs(file));
        Assert.That(File.ReadAllText(path), Is.EqualTo(raw));
    }

    [Test]
    public void ExternalEditsCannotBeSilentlyOverwritten()
    {
        var external = File.ReadAllText(path).Replace("No room", "No space");
        File.WriteAllText(path, external);
        Assert.Throws<IOException>(() => snapshot.Save(new Dictionary<string, Wording> { [Key] = new("Another draft") }));
        Assert.That(File.ReadAllText(path), Is.EqualTo(external));
        Assert.That(directory.GetFiles(), Has.Length.EqualTo(1));
    }

    [Test]
    public void InvalidOrMissingKeysDoNotTouchDisk()
    {
        var original = File.ReadAllBytes(path);
        Assert.Throws<FormatException>(() => snapshot.Save(new Dictionary<string, Wording> { [Key] = new("{x:decimal}") }));
        Assert.Throws<KeyNotFoundException>(() => snapshot.Save(new Dictionary<string, Wording> { ["new"] = new("No") }));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
    }
}
