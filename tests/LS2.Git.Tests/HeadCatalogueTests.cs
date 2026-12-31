using LS2.Tests;

namespace LS2.Git.Tests;

public class HeadCatalogueTests
{
    [Test]
    public async Task NoCommitOrNoCommittedFileMakesEveryKeyNew()
    {
        using var repo = new GitFixture();
        var empty = await HeadCatalogue.ReadAsync(repo.CataloguePath);
        Assert.That(empty, Is.Not.Null);
        Assert.That(CatalogueChanges.Compare(empty, "hello", "")?.IsNew, Is.True);
        repo.Run("commit", "--allow-empty", "-m", "No catalogue yet");
        repo.Run("add", "--", repo.FileName);
        Assert.That(await HeadCatalogue.ReadAsync(repo.CataloguePath), Is.EqualTo(empty));
    }

    [Test]
    public async Task ReadOnlyComparisonSkipsTheIndexAndUsesTheLinkedWorktreesOwnHead()
    {
        using var repo = new GitFixture();
        repo.Commit();
        var other = Path.Combine(repo.Root, "another worktree");
        repo.Run("worktree", "add", "-q", "-b", "example", other);
        var path = Path.Combine(other, repo.FileName);
        var original = File.ReadAllText(path);
        File.WriteAllText(path, original.Replace("No room", "Staged"));
        repo.Run("-C", other, "add", "--", repo.FileName);
        File.WriteAllText(path, original.Replace("No room", "Unstaged"));
        var stage = repo.Run("-C", other, "diff", "--cached");
        var unstaged = repo.Run("-C", other, "diff");
        var initial = await HeadCatalogue.ReadAsync(path);
        Assert.That(initial!.Catalogue!.Entries["inventory.full"].Wording.Text, Does.StartWith("No room"));
        Assert.That(await HeadCatalogue.ReadAsync(path, initial), Is.SameAs(initial));
        Assert.That(repo.Run("-C", other, "diff", "--cached"), Is.EqualTo(stage));
        Assert.That(repo.Run("-C", other, "diff"), Is.EqualTo(unstaged));
        repo.Run("-C", other, "commit", "-qm", "Staged only");
        var updated = await HeadCatalogue.ReadAsync(path, initial);
        Assert.That(updated!.Catalogue!.Entries["inventory.full"].Wording.Text, Does.StartWith("Staged"));
        Assert.That(await HeadCatalogue.ReadAsync(repo.CataloguePath, initial), Is.SameAs(initial));
    }

    [Test]
    public async Task OutsideARepositoryThereIsNoComparison()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.That(await HeadCatalogue.ReadAsync(path), Is.Null);
            Assert.That(CatalogueChanges.Compare(null, "key", "text"), Is.Null);
        }
        finally { File.Delete(path); }
    }
}
