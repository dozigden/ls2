namespace LS2.Core.Tests;

public class EditSessionTests
{
    private const string Greeting = "wizard.greeting";
    private const string Other = "inventory.full";
    private DirectoryInfo folder = null!;
    private string path = null!;
    private EditSession session = null!;
    private Wording original = null!;

    [SetUp]
    public void Start()
    {
        folder = Directory.CreateTempSubdirectory("ls2-session-");
        path = Path.Combine(folder.FullName, "workshop.json");
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"), path);
        session = new EditSession(CatalogueFile.Open(path));
        original = session.Get(Greeting);
    }

    [TearDown]
    public void CleanUp() => folder.Delete(true);

    private void ExternalEdit(string key, string text) =>
        CatalogueFile.Open(path).Save(new Dictionary<string, Wording> { [key] = new(text) });

    [Test]
    public void HistoryGroupsTypingAndSeparatesFieldsAndSaves()
    {
        session.Edit(Greeting, new("H"));
        session.Edit(Greeting, new("Hello"));
        session.Edit(Greeting, new("Hello", "First meeting"));
        session.Edit(Other, new("No space"));
        session.Save();
        Assert.That(session.IsDirty, Is.False);
        Assert.That(session.Undo(), Is.EqualTo(Other));
        Assert.That(session.Undo(), Is.EqualTo(Greeting));
        Assert.That(session.Get(Greeting), Is.EqualTo(new Wording("Hello")));
        session.Undo();
        Assert.That(session.Get(Greeting), Is.EqualTo(original));
        Assert.That(session.CanUndo, Is.False);
        session.Redo();
        session.Redo();
        session.Redo();
        Assert.That(session.IsDirty, Is.False);
        session.Undo();
        session.Edit(Other, new("More"));
        Assert.That(session.CanRedo, Is.False);
    }

    [Test]
    public void IndependentChangesMergeEvenWhenTheWatcherMissesTheWrite()
    {
        session.Edit(Greeting, new("A local change"));
        ExternalEdit(Other, "Changed by agent");
        session.Save();
        var saved = CatalogueFile.Open(path).Catalogue.Entries;
        Assert.That(saved[Other].Wording.Text, Is.EqualTo("Changed by agent"));
        Assert.That(saved[Greeting].Wording.Text, Is.EqualTo("A local change"));
        session.Undo();
        Assert.That(session.Get(Other).Text, Is.EqualTo("Changed by agent"));
        Assert.That(session.Get(Greeting), Is.EqualTo(original));
    }

    [Test]
    public async Task SimultaneousIndependentSavesPreserveBothEdits()
    {
        var peer = new EditSession(CatalogueFile.Open(path));
        session.Edit(Greeting, new("From the first window"));
        peer.Edit(Other, new("From the second window"));
        using var ready = new Barrier(2);
        void Save(EditSession writer)
        {
            ready.SignalAndWait();
            writer.Save();
        }
        await Task.WhenAll(Task.Run(() => Save(session)), Task.Run(() => Save(peer)));
        var entries = CatalogueFile.Open(path).Catalogue.Entries;
        Assert.That(entries[Greeting].Wording.Text, Is.EqualTo("From the first window"));
        Assert.That(entries[Other].Wording.Text, Is.EqualTo("From the second window"));
        Assert.That(session.IsDirty || peer.IsDirty, Is.False);
    }

    [Test]
    public async Task SimultaneousOverlappingSavesKeepTheLosingDraft()
    {
        var peer = new EditSession(CatalogueFile.Open(path));
        session.Edit(Greeting, new("First"));
        peer.Edit(Greeting, new("Second"));
        using var ready = new Barrier(2);
        bool Save(EditSession writer)
        {
            ready.SignalAndWait();
            try { writer.Save(); return true; }
            catch (IOException) { return false; }
        }
        var saved = await Task.WhenAll(Task.Run(() => Save(session)), Task.Run(() => Save(peer)));
        Assert.That(saved.Count(ok => ok), Is.EqualTo(1));
        var loser = saved[0] ? peer : session;
        Assert.That(loser.HasConflict(Greeting), Is.True);
        Assert.That(loser.Get(Greeting).Text, Is.EqualTo(saved[0] ? "Second" : "First"));
        Assert.That(CatalogueFile.Open(path).Catalogue.Entries[Greeting].Wording.Text,
            Is.EqualTo(saved[0] ? "First" : "Second"));
    }

    [Test]
    public void SameEditIsAcceptedAndOverlappingChangeDoesNotOverwriteEitherSide()
    {
        session.Edit(Greeting, new("Both"));
        ExternalEdit(Greeting, "Both");
        session.Refresh();
        Assert.That(session.IsDirty, Is.False);
        session.Edit(Greeting, new("Mine"));
        ExternalEdit(Greeting, "Theirs");
        Assert.Throws<IOException>(() => session.Save());
        session.Refresh();
        Assert.That(session.HasConflict(Greeting), Is.True);
        Assert.That(session.Get(Greeting).Text, Is.EqualTo("Mine"));
        Assert.That(CatalogueFile.Open(path).Catalogue.Entries[Greeting].Wording.Text, Is.EqualTo("Theirs"));
        ExternalEdit(Greeting, "Mine");
        session.Refresh();
        Assert.That(session.IsDirty, Is.False);
        Assert.That(session.CanUndo, Is.False);
    }

    [Test]
    public void RemovingAnEditedKeyLeavesACopyableDraftAndBlocksSave()
    {
        session.Edit(Greeting, new("Keep me"));
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"greeting\"", "\"renamed\""));
        session.Refresh();
        Assert.That(session.Keys, Does.Contain("wizard.renamed").And.Contain(Greeting));
        Assert.That(session.Get(Greeting).Text, Is.EqualTo("Keep me"));
        Assert.Throws<IOException>(() => session.Save());
        Assert.That(session.CanUndo, Is.False);
        Assert.That(File.ReadAllText(path), Does.Not.Contain("Keep me"));
    }

    [Test]
    public void PartialOrMissingFileDoesNotReplaceTheLastValidSnapshot()
    {
        session.Edit(Greeting, new("Keep me"));
        var raw = File.ReadAllText(path);
        File.Delete(path);
        Assert.Throws<FileNotFoundException>(() => session.Refresh());
        File.WriteAllText(path, "{");
        Assert.Throws<FormatException>(() => session.Save());
        Assert.That(session.Get(Greeting).Text, Is.EqualTo("Keep me"));
        File.WriteAllText(path, raw);
        session.Save();
        Assert.That(File.ReadAllText(path), Does.Contain("Keep me"));
    }

    [Test]
    public void RestoredDraftChecksTheOriginalAgainstDisk()
    {
        session.Edit(Greeting, new("Before the crash"));
        ExternalEdit(Greeting, "Changed after crash");
        var restored = new EditSession(CatalogueFile.Open(path));
        restored.Restore(session.Drafts);
        Assert.That(restored.Get(Greeting).Text, Is.EqualTo("Before the crash"));
        Assert.That(restored.CanUndo, Is.False);
        Assert.Throws<IOException>(() => restored.Save());
    }
}
