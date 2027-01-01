using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using LS2.Core;
using LS2.Tests;

namespace LS2.Desktop.Tests;

public class GitReviewTests
{
    [AvaloniaTest]
    public async Task ChangesOnlyFollowsEditsAndAnExternalCommit()
    {
        using var repo = new GitFixture();
        repo.Commit();
        File.WriteAllText(repo.CataloguePath, File.ReadAllText(repo.CataloguePath)
            .Replace("No room", "No more space").Replace("\"try_again\"", "\"retry\""));
        var window = new MainWindow(new RecoveryStore(Path.Combine(repo.Root, "recovery")),
            new RecentCatalogues(Path.Combine(repo.Root, "recent.json")));
        window.Show();
        await window.OpenCatalogue(repo.CataloguePath);
        var browser = (CatalogueBrowser)window.DataContext!;
        var toggle = window.FindControl<CheckBox>("ChangesOnly")!;
        await WaitFor(() => toggle.IsEnabled);
        var root = browser.Groups.Single();
        Assert.That((root.NewCount, root.ChangedCount, root.DeletedCount), Is.EqualTo((1, 1, 1)));
        var lesson = root.Children.First().Children.Single();
        Assert.That((lesson.NewCount, lesson.ChangedCount, lesson.DeletedCount), Is.EqualTo((1, 0, 1)));
        toggle.IsChecked = true;
        root = browser.Groups.Single();
        Assert.That((root.NewCount, root.ChangedCount, root.DeletedCount), Is.EqualTo((1, 1, 1)));
        Assert.That(browser.Rows.Select(r => r.Key), Is.EqualTo(new[]
            { "wizard.worker_lesson.retry", "inventory.full", "wizard.worker_lesson.try_again" }));
        Assert.That(browser.Rows.First().IsNew, Is.True);
        Assert.That(browser.Groups[0].Keys.Count, Is.EqualTo(2));
        browser.SelectedRow = browser.Rows.Last();
        var deleted = browser.SelectedRow;
        Assert.That(deleted.IsDeleted, Is.True);
        Assert.That(deleted.IsModified || deleted.IsNew, Is.False);
        var wording = window.FindControl<TextBox>("Wording")!;
        var description = window.FindControl<TextBox>("Description")!;
        Assert.That(wording.IsReadOnly && description.IsReadOnly, Is.True);
        Assert.That(wording.Text, Does.StartWith("There we are"));
        deleted.Text = "Replacement";
        deleted.Description = "Replacement";
        Assert.That(browser.Session.IsDirty, Is.False);
        browser.SelectedRow = browser.Rows.Single(r => r.IsModified);
        Assert.That(wording.IsReadOnly || description.IsReadOnly, Is.False);
        var previous = window.FindControl<TextBox>("Committed")!;
        Assert.That(previous.IsReadOnly, Is.True);
        Assert.That(previous.Text, Does.StartWith("No room"));
        Assert.That(browser.SelectedRow.IsModified, Is.True);
        wording.Text = previous.Text;
        Assert.That(browser.Rows.Count, Is.EqualTo(2));
        Assert.That(browser.Rows.First().IsNew, Is.True);
        Assert.That(browser.Rows.Last().IsDeleted, Is.True);
        Assert.That(browser.Groups.Single().ChangedCount, Is.Zero);
        Assert.That(browser.SelectedRow, Is.Null);
        Assert.That(browser.Session.IsDirty, Is.True);
        browser.ApplyHistory(false);
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo("inventory.full"));
        Assert.That(browser.Groups.Single().ChangedCount, Is.EqualTo(1));
        Assert.That(browser.Session.IsDirty, Is.False);
        browser.Query = "retry";
        Assert.That(browser.Rows.Count, Is.EqualTo(1));
        browser.Query = "";
        repo.Commit();
        await WaitFor(() => browser.NoChanges);
        Assert.That(browser.Rows, Is.Empty);
        Assert.That(browser.Session.IsDirty, Is.False);
        window.Close();
    }

    [AvaloniaTest]
    public async Task ChangesAreIndependentOfDraftsAndUndo()
    {
        using var repo = new GitFixture();
        repo.Commit();
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        await browser.RefreshHeadAsync();
        browser.SelectedRow!.Description = "Description change";
        Assert.That(browser.SelectedRow.IsModified, Is.False);
        Assert.That(browser.Groups.Single().ChangedCount, Is.Zero);
        var original = browser.SelectedRow.Text;
        browser.SelectedRow.Text = "New greeting";
        Assert.That(browser.SelectedRow.PreviousText, Is.EqualTo(original));
        browser.ChangesOnly = true;
        Assert.That(browser.Rows.Single().Key, Is.EqualTo("wizard.greeting"));
        Assert.That(browser.Groups[0].Children.Single().Name, Is.EqualTo("wizard"));
        browser.ApplyHistory(false);
        Assert.That(browser.NoChanges, Is.True);
        Assert.That(browser.Session.IsDirty, Is.True);
        browser.ApplyHistory(true);
        Assert.That(browser.Rows.Single().IsModified, Is.True);
        Assert.That(browser.Synchronize(save: true), Is.True);
        Assert.That(browser.Rows.Single().IsDirty, Is.False);
        Assert.That(browser.Rows.Single().IsModified, Is.True);
        Assert.That(browser.Groups.Single().ChangedCount, Is.EqualTo(1));
        browser.SelectedRow!.Text = original;
        Assert.That(browser.NoChanges, Is.True);
        Assert.That(browser.Session.IsDirty, Is.True);
        browser.ChangesOnly = false;
        Assert.That(browser.Rows.Count, Is.EqualTo(5));
    }

    [AvaloniaTest]
    public async Task DeletedBranchesRemainVisibleUntilCommitted()
    {
        using var repo = new GitFixture();
        repo.Commit();
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        await browser.RefreshHeadAsync();
        var json = JsonNode.Parse(File.ReadAllText(repo.CataloguePath))!;
        json["strings"]!["wizard"]!.AsObject().Remove("worker_lesson");
        File.WriteAllText(repo.CataloguePath, json.ToJsonString());
        Assert.That(browser.Synchronize(), Is.True);

        var root = browser.Groups.Single();
        var wizard = root.Children.Single(g => g.Name == "wizard");
        Assert.That(root.DeletedCount, Is.EqualTo(2));
        Assert.That(wizard.DeletedCount, Is.EqualTo(2));
        Assert.That(wizard.Children.Single().DeletedCount, Is.EqualTo(2));
        Assert.That(root.Keys.Count, Is.EqualTo(3));
        Assert.That(browser.Rows.Count, Is.EqualTo(5));
        browser.SelectedGroup = wizard.Children.Single();
        Assert.That(browser.Rows.Select(row => row.Code), Is.EqualTo(new[] { "upside_down", "try_again" }));
        Assert.That(browser.Rows.All(row => row.IsDeleted), Is.True);
        Assert.That(browser.SelectedRow!.Description, Does.StartWith("After Mara"));
        Assert.That(browser.SelectedRow.Text, Does.Contain("upside down"));

        browser.ChangesOnly = true;
        Assert.That(browser.NoChanges, Is.False);
        Assert.That(browser.Groups.Single().DeletedCount, Is.EqualTo(2));
        Assert.That(browser.Rows.Count, Is.EqualTo(2));
        browser.Query = "UPSIDE DOWN";
        Assert.That(browser.Rows.Single().Key, Is.EqualTo("wizard.worker_lesson.upside_down"));
        browser.Query = "try_again";
        Assert.That(browser.Rows.Single().IsDeleted, Is.True);
        browser.Query = "";
        repo.Commit();
        await browser.RefreshHeadAsync();
        Assert.That(browser.NoChanges, Is.True);
        Assert.That(browser.Rows, Is.Empty);
        Assert.That(browser.SelectedRow, Is.Null);
        Assert.That(browser.Groups.Single().Children, Is.Empty);
    }

    [AvaloniaTest]
    public async Task DeletedRowsTrackTheCommittedWordingAndBecomeEditableWhenBackOnDisk()
    {
        using var repo = new GitFixture();
        repo.Commit();
        var original = File.ReadAllText(repo.CataloguePath);
        var json = JsonNode.Parse(original)!;
        json["strings"]!["inventory"]!.AsObject().Remove("full");
        var removed = json.ToJsonString();
        File.WriteAllText(repo.CataloguePath, removed);
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        await browser.RefreshHeadAsync();
        browser.Query = "No room";
        Assert.That(browser.Rows.Single().IsDeleted, Is.True);

        // Commit different wording while leaving the same deletion in the working copy.
        File.WriteAllText(repo.CataloguePath, original.Replace("No room", "No space"));
        repo.Commit();
        File.WriteAllText(repo.CataloguePath, removed);
        await browser.RefreshHeadAsync();
        Assert.That(browser.Rows, Is.Empty);
        browser.Query = "No space";
        Assert.That(browser.Rows.Single().IsDeleted, Is.True);
        Assert.That(browser.SelectedRow!.Text, Does.StartWith("No space"));

        File.WriteAllText(repo.CataloguePath, original.Replace("No room", "No space"));
        Assert.That(browser.Synchronize(), Is.True);
        Assert.That(browser.Rows.Single().IsDeleted, Is.False);
        Assert.That(browser.Groups.Single().DeletedCount, Is.Zero);
        browser.SelectedRow!.Text = "Updated";
        Assert.That(browser.CanSave, Is.True);
    }

    [AvaloniaTest]
    public async Task CountsFollowWordingAndBaselineChangesWithTheSameKeys()
    {
        using var repo = new GitFixture();
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        var root = browser.Groups.Single();
        await browser.RefreshHeadAsync();
        Assert.That(root.NewCount, Is.EqualTo(5));
        Assert.That(root.Children.First().NewCount, Is.EqualTo(3));
        repo.Commit();
        await browser.RefreshHeadAsync();
        Assert.That(root.NewCount, Is.Zero);

        var row = browser.Rows.Single(r => r.Key == "wizard.worker_lesson.try_again");
        var lesson = root.Children.First().Children.Single();
        row.Description = "Note";
        Assert.That(root.ChangedCount, Is.Zero);
        row.Text = "Try";
        row.Text = "Try again";
        Assert.That(root.ChangedCount, Is.EqualTo(1));
        Assert.That(lesson.ChangedCount, Is.EqualTo(1));
        Assert.That(root.Children.Last().ChangedCount, Is.Zero);
        row.Text = row.PreviousText!;
        Assert.That(lesson.ChangedCount, Is.Zero);

        File.WriteAllText(repo.CataloguePath, File.ReadAllText(repo.CataloguePath).Replace("No room", "No space"));
        Assert.That(browser.Synchronize(), Is.True);
        Assert.That(root.ChangedCount, Is.EqualTo(1));
        Assert.That(root.Children.Last().ChangedCount, Is.EqualTo(1));
        repo.Commit();
        await browser.RefreshHeadAsync();
        Assert.That(root.ChangedCount, Is.Zero);
    }

    [AvaloniaTest]
    public async Task DeletedKeyWithAConflictingDraftCountsOnce()
    {
        using var repo = new GitFixture();
        repo.Commit();
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        await browser.RefreshHeadAsync();
        browser.Rows.Last().Text = "Unsaved wording";
        var json = JsonNode.Parse(File.ReadAllText(repo.CataloguePath))!;
        json["strings"]!["inventory"]!.AsObject().Remove("full");
        File.WriteAllText(repo.CataloguePath, json.ToJsonString());
        Assert.That(browser.Synchronize(), Is.False);
        var root = browser.Groups.Single();
        Assert.That((root.NewCount, root.ChangedCount, root.DeletedCount), Is.EqualTo((0, 0, 1)));
        var deleted = browser.Rows.Single(row => row.Key == "inventory.full");
        Assert.That(deleted.IsDeleted, Is.True);
        Assert.That(deleted.IsModified, Is.False);
        Assert.That(deleted.Text, Is.EqualTo("Unsaved wording"));
        Assert.That(deleted.PreviousText, Does.StartWith("No room"));
        Assert.That(deleted.ShowComparison, Is.True);
        browser.ChangesOnly = true;
        Assert.That(browser.Rows.Single().Text, Is.EqualTo("Unsaved wording"));
    }

    [AvaloniaTest]
    public async Task BrokenCommittedFileDoesNotPreventEditing()
    {
        using var repo = new GitFixture();
        var valid = File.ReadAllText(repo.CataloguePath);
        File.WriteAllText(repo.CataloguePath, "{");
        repo.Commit();
        File.WriteAllText(repo.CataloguePath, valid);
        var browser = new CatalogueBrowser(new EditSession(CatalogueFile.Open(repo.CataloguePath)));
        await browser.RefreshHeadAsync();
        Assert.That(browser.CanCompare, Is.False);
        Assert.That(browser.GitHint, Does.Contain("unavailable"));
        browser.SelectedRow!.Text = "Updated wording";
        Assert.That(browser.CanSave, Is.True);
        var root = browser.Groups.Single();
        Assert.That((root.NewCount, root.ChangedCount, root.DeletedCount), Is.EqualTo((0, 0, 0)));
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var n = 0; n < 150 && !condition(); n++) await Task.Delay(50);
        Assert.That(condition(), Is.True);
    }
}
