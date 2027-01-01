using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using LS2.Core;

namespace LS2.Desktop.Tests;

public class EditingTests
{
    private const string Greeting = "wizard.greeting";
    private DirectoryInfo directory = null!;
    private string path = null!;
    private RecoveryStore recovery = null!;
    private string RecentPath => Path.Combine(directory.FullName, "recent.json");
    private RecentCatalogues recent = null!;
    private string[] DraftFiles => Directory.GetFiles(directory.FullName, "*.json", SearchOption.AllDirectories)
        .Where(file => file != path && file != RecentPath).ToArray();

    [SetUp]
    public void SetUp()
    {
        directory = Directory.CreateTempSubdirectory("ls2-editing-");
        path = Path.Combine(directory.FullName, "workshop.json");
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"), path);
        recent = new RecentCatalogues(RecentPath);
        recovery = new RecoveryStore(Path.Combine(directory.FullName, "drafts"));
    }

    [TearDown]
    public void CleanUp() => directory.Delete(true);

    private async Task<MainWindow> Open()
    {
        var window = new MainWindow(recovery, recent);
        window.Show();
        await window.OpenCatalogue(path);
        return window;
    }

    private static void Shortcut(MainWindow window, PhysicalKey key, bool shift = false)
    {
        var modifiers = RawInputModifiers.Control | (shift ? RawInputModifiers.Shift : 0);
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 80 && !condition(); i++) await Task.Delay(25);
        Assert.That(condition(), Is.True);
    }

    private static async Task Choose(MainWindow window, string label)
    {
        await WaitFor(() => window.OwnedWindows.Count > 0);
        var dialog = window.OwnedWindows.Single();
        var button = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == label);
        button.Focus();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await WaitFor(() => window.OwnedWindows.Count == 0);
    }

    [AvaloniaTest]
    public async Task TypeNavigateUndoRedoAndSave()
    {
        var window = await Open();
        var vm = (CatalogueBrowser)window.DataContext!;
        var wording = window.FindControl<TextBox>("Wording")!;
        var description = window.FindControl<TextBox>("Description")!;
        var list = window.FindControl<ListBox>("Strings")!;
        var original = File.ReadAllText(path);
        wording.Focus();
        wording.SelectAll();
        window.KeyTextInput("Welcome");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyTextInput("{name}!");
        Assert.That(vm.SelectedRow!.Preview, Is.EqualTo("Welcome {name}!"));
        Assert.That(window.Title, Does.StartWith("*"));
        Assert.That(vm.Groups.Single().Children.First().IsDirty, Is.True);
        description.Focus();
        window.KeyTextInput("First greeting");
        list.SelectedIndex = 1;
        Assert.That(wording.Text, Does.Contain("plans upside down"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Shortcut(window, PhysicalKey.Z);
        Assert.That(vm.SelectedRow!.Key, Is.EqualTo(Greeting));
        Assert.That(description.Text, Is.Null.Or.Empty);
        Shortcut(window, PhysicalKey.Z, true);
        Assert.That(description.Text, Is.EqualTo("First greeting"));
        Shortcut(window, PhysicalKey.S);
        var saved = CatalogueFile.Open(path).Catalogue.Entries[Greeting];
        Assert.That(saved.Wording, Is.EqualTo(new Wording("Welcome\n{name}!", "First greeting")));
        Assert.That(vm.Session.IsDirty, Is.False);
        Assert.That(window.Title, Does.Not.StartWith("*"));
        Shortcut(window, PhysicalKey.Z);
        Assert.That(vm.Session.IsDirty, Is.True);
        Shortcut(window, PhysicalKey.Y);
        Assert.That(vm.Session.IsDirty, Is.False);
        window.Close();
    }

    [AvaloniaTest]
    public async Task RecentMenuReopensByFullPathAcrossWindows()
    {
        var first = Path.Combine(directory.FullName, "winter_garden", "game", "strings", "en-GB.json");
        var second = Path.Combine(directory.FullName, "summer project", "game", "strings", "en-GB.json");
        foreach (var catalogue in new[] { first, second })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(catalogue)!);
            File.Copy(path, catalogue);
        }
        var window = new MainWindow(recovery, recent);
        window.Show();
        await window.OpenCatalogue(first);
        await window.OpenCatalogue(second);
        window.Close();

        var reopened = new MainWindow(recovery, new RecentCatalogues(RecentPath));
        reopened.Show();
        try
        {
            await WaitFor(() => reopened.IsActive);
            var button = reopened.FindControl<Button>("RecentButton")!;
            button.Focus();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(button)!;
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.That(AutomationProperties.GetName(items[0]), Is.EqualTo(second));
            Assert.That(AutomationProperties.GetName(items[1]), Is.EqualTo(first));
            var header = (TextBlock)items[1].Header!;
            Assert.That(string.Concat(header.Inlines!.OfType<Run>().Select(run => run.Text)), Is.EqualTo(first));
            await WaitFor(() => header.Bounds.Width > 0);
            var popup = TopLevel.GetTopLevel(header)!;
            await WaitFor(() => items[1].Focus());
            popup.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            popup.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await WaitFor(() => reopened.DataContext is CatalogueBrowser && !menu.IsOpen);
            Assert.That(((CatalogueBrowser)reopened.DataContext!).Session.File.Path, Is.EqualTo(first));
            Assert.That(recent.Read(), Is.EqualTo(new[] { first, second }));

            File.Delete(second);
            await reopened.OpenCatalogue(second);
            Assert.That(((CatalogueBrowser)reopened.DataContext!).Session.File.Path, Is.EqualTo(first));
            Assert.That(recent.Read(), Is.EqualTo(new[] { first, second }));
            Assert.That(reopened.FindControl<TextBlock>("Message")!.Text, Does.Contain(second));

            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(button)!;
            Assert.That(AutomationProperties.GetName(menu.Items.OfType<MenuItem>().First()), Is.EqualTo(first));
            menu.Items.OfType<MenuItem>().Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            Assert.That(recent.Read(), Is.Empty);
            Assert.That(File.Exists(first), Is.True);
        }
        finally { reopened.Close(); }
    }

    [Test]
    public void HistoryRecoversFromInvalidDataAndKeepsTenDistinctPaths()
    {
        File.WriteAllText(RecentPath, "{");
        Assert.That(recent.Read(), Is.Empty);
        var paths = Enumerable.Range(0, 12).Select(i => Path.Combine(directory.FullName, $"{i}", "en-GB.json")).ToArray();
        foreach (var catalogue in paths) recent.Remember(catalogue);
        var otherWindow = new RecentCatalogues(RecentPath);
        otherWindow.Remember(paths[5]);
        Assert.That(recent.Read(), Is.EqualTo(paths.Reverse().Prepend(paths[5]).Distinct().Take(10)));
    }

    [AvaloniaTest]
    public async Task UnwritableHistoryDoesNotPreventOpening()
    {
        var window = new MainWindow(recovery, new RecentCatalogues(Path.Combine(path, "recent.json")));
        window.Show();
        try
        {
            await window.OpenCatalogue(path);
            Assert.That(((CatalogueBrowser)window.DataContext!).Session.File.Path, Is.EqualTo(path));
            Assert.That(window.FindControl<TextBlock>("Message")!.Text, Does.Contain("Cannot update recent"));
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public async Task SwitchingFilesRespectsCancelAndSave()
    {
        var second = Path.Combine(directory.FullName, "next.json");
        File.Copy(path, second);
        var window = await Open();
        var wording = window.FindControl<TextBox>("Wording")!;
        wording.Text = "Before switching";
        var opening = window.OpenCatalogue(second);
        await Choose(window, "Cancel");
        await opening;
        Assert.That(wording.Text, Is.EqualTo("Before switching"));
        Assert.That(recent.Read(), Is.EqualTo(new[] { path }));
        opening = window.OpenCatalogue(second);
        await Choose(window, "Save");
        await opening;
        Assert.That(File.ReadAllText(path), Does.Contain("Before switching"));
        Assert.That(recent.Read(), Is.EqualTo(new[] { second, path }));
        Assert.That(wording.Text, Does.Contain("Welcome to my old tower"));
        Assert.That(((CatalogueBrowser)window.DataContext!).CanUndo, Is.False);
        window.Close();
    }

    [AvaloniaTest]
    public async Task UndoFindsAnEntryOutsideTheCurrentSearchAndGroup()
    {
        var window = await Open();
        var browser = (CatalogueBrowser)window.DataContext!;
        var wording = window.FindControl<TextBox>("Wording")!;
        wording.Text = "First draft";
        browser.SelectedGroup = browser.Groups[0].Children.Last();
        browser.Query = "inventory.full";
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo("inventory.full"));
        Shortcut(window, PhysicalKey.Z);
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo(Greeting));
        Assert.That(wording.Text, Does.Contain("Welcome to my old tower"));
        Assert.That(browser.Query, Is.Empty);
        window.Close();
    }

    [AvaloniaTest]
    public async Task InvalidDraftBlocksSaveAndCanBeFixed()
    {
        var window = await Open();
        var vm = (CatalogueBrowser)window.DataContext!;
        var wording = window.FindControl<TextBox>("Wording")!;
        wording.Text = "Welcome {name";
        Shortcut(window, PhysicalKey.S);
        Assert.That(vm.Problem, Does.Contain(Greeting));
        Assert.That(File.ReadAllText(path), Does.Not.Contain("Welcome {name"));
        wording.Text = "Welcome {name}";
        Assert.That(vm.CanSave, Is.True);
        Shortcut(window, PhysicalKey.S);
        Assert.That(File.ReadAllText(path), Does.Contain("Welcome {name}"));
        window.Close();
    }

    [AvaloniaTest]
    public async Task WatcherHandlesReplacementsAndProtectsDeletedDrafts()
    {
        var window = await Open();
        var vm = (CatalogueBrowser)window.DataContext!;
        var wording = window.FindControl<TextBox>("Wording")!;
        wording.Text = "Local";
        var replacement = path + ".new";
        File.WriteAllText(replacement, File.ReadAllText(path).Replace("No room", "No space"));
        File.Move(replacement, path, true);
        await WaitFor(() => vm.Rows.Last().Preview.Contains("No space"));
        Assert.That(wording.Text, Is.EqualTo("Local"));
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"greeting\"", "\"renamed\""));
        await WaitFor(() => vm.HasProblem);
        Assert.That(vm.Problem, Does.Contain(Greeting));
        Assert.That(wording.Text, Is.EqualTo("Local"));
        Assert.That(vm.CanSave, Is.False);
        window.Close();
        await Choose(window, "Discard");
        Assert.That(window.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task ExternalWordingChangesReapplySearchAndPreserveMatchingSelection()
    {
        var window = await Open();
        var browser = (CatalogueBrowser)window.DataContext!;
        browser.Query = "CUPBOARD";
        Assert.That(browser.Rows, Is.Empty);
        var original = File.ReadAllText(path);
        var first = original.Replace("No room", "In the cupboard");
        File.WriteAllText(path, first);
        await WaitFor(() => browser.Rows.Count == 1);
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo("inventory.full"));
        var both = first.Replace("Welcome", "Cupboard");
        File.WriteAllText(path, both);
        await WaitFor(() => browser.Rows.Count == 2);
        Assert.That(browser.SelectedRow!.Key, Is.EqualTo("inventory.full"));
        File.WriteAllText(path, original.Replace("Welcome", "Cupboard"));
        await WaitFor(() => browser.Rows.Count == 1);
        Assert.That(browser.Rows.Single().Key, Is.EqualTo(Greeting));
        Assert.That(browser.SelectedRow, Is.Null, "Do not redirect typing to the remaining search result");
        File.WriteAllText(path, original);
        await WaitFor(() => browser.Rows.Count == 0);
        window.Close();
    }

    [AvaloniaTest]
    public async Task CloseCanCancelOrSaveAndRecoveryIsCleared()
    {
        var window = await Open();
        window.FindControl<TextBox>("Wording")!.Text = "A draft";
        await WaitFor(() => DraftFiles.Length == 1);
        Assert.That(File.ReadAllText(DraftFiles.Single()), Does.Contain("A draft"));
        window.Close();
        await Choose(window, "Cancel");
        Assert.That(window.IsVisible, Is.True);
        window.Close();
        await Choose(window, "Save");
        await WaitFor(() => !window.IsVisible);
        Assert.That(File.ReadAllText(path), Does.Contain("A draft"));
        Assert.That(DraftFiles, Is.Empty);
    }

    [AvaloniaTest]
    public async Task AnotherWindowCannotClaimOverwriteOrClearALiveDraft()
    {
        var first = await Open();
        first.FindControl<TextBox>("Wording")!.Text = "First window draft";
        await WaitFor(() => DraftFiles.Length == 1);
        var firstFile = DraftFiles.Single();
        var second = await Open().WaitAsync(TimeSpan.FromSeconds(3));
        var browser = (CatalogueBrowser)second.DataContext!;
        Assert.That(browser.Session.IsDirty, Is.False);
        browser.SelectedRow = browser.Rows.Last();
        second.FindControl<TextBox>("Wording")!.Text = "Second window draft";
        await WaitFor(() => DraftFiles.Length == 2);
        Assert.That(File.ReadAllText(firstFile), Does.Contain("First window draft"));
        Shortcut(second, PhysicalKey.S);
        Assert.That(browser.Session.IsDirty, Is.False);
        Assert.That(DraftFiles.Single(), Is.EqualTo(firstFile));
        Assert.That(File.ReadAllText(firstFile), Does.Contain("First window draft"));
        second.Close();
        first.Close();
        await Choose(first, "Discard");
        Assert.That(DraftFiles, Is.Empty);
    }

    [AvaloniaTest]
    public async Task RecoveryIsOfferedWithoutWritingTheProjectFile()
    {
        var crashed = new EditSession(CatalogueFile.Open(path));
        crashed.Edit(Greeting, new("Unsaved"));
        using (var copy = recovery.Open(path)) copy.Write(crashed);
        var window = new MainWindow(recovery, recent);
        window.Show();
        var opening = window.OpenCatalogue(path);
        await Choose(window, "Restore");
        await opening;
        Assert.That(window.FindControl<TextBox>("Wording")!.Text, Is.EqualTo("Unsaved"));
        Assert.That(File.ReadAllText(path), Does.Not.Contain("Unsaved"));
        window.Close();
        await Choose(window, "Discard");
        Assert.That(DraftFiles, Is.Empty);
    }
}
