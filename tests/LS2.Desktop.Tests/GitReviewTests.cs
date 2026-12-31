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
        var window = new MainWindow(new RecoveryStore(Path.Combine(repo.Root, "recovery")));
        window.Show();
        await window.OpenCatalogue(repo.CataloguePath);
        var browser = (CatalogueBrowser)window.DataContext!;
        var toggle = window.FindControl<CheckBox>("ChangesOnly")!;
        await WaitFor(() => toggle.IsEnabled);
        toggle.IsChecked = true;
        Assert.That(browser.Rows.Select(r => r.Key), Is.EqualTo(new[] { "wizard.worker_lesson.retry", "inventory.full" }));
        Assert.That(browser.Rows.First().IsNew, Is.True);
        Assert.That(browser.Groups[0].Keys.Count, Is.EqualTo(2));
        browser.SelectedRow = browser.Rows.Last();
        var previous = window.FindControl<TextBox>("Committed")!;
        Assert.That(previous.IsReadOnly, Is.True);
        Assert.That(previous.Text, Does.StartWith("No room"));
        Assert.That(browser.SelectedRow.IsModified, Is.True);
        var wording = window.FindControl<TextBox>("Wording")!;
        wording.Text = previous.Text;
        Assert.That(browser.Rows.Single().IsNew, Is.True);
        Assert.That(browser.SelectedRow, Is.Null);
        Assert.That(browser.Session.IsDirty, Is.True);
        browser.ApplyHistory(false);
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo("inventory.full"));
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
        browser.SelectedRow!.Text = original;
        Assert.That(browser.NoChanges, Is.True);
        Assert.That(browser.Session.IsDirty, Is.True);
        browser.ChangesOnly = false;
        Assert.That(browser.Rows.Count, Is.EqualTo(5));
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
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var n = 0; n < 150 && !condition(); n++) await Task.Delay(50);
        Assert.That(condition(), Is.True);
    }
}
