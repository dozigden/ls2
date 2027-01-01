using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using LS2.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessApp))]

namespace LS2.Desktop.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class BrowserTests
{
    private DirectoryInfo directory = null!;

    [SetUp]
    public void SetUp() => directory = Directory.CreateTempSubdirectory("ls2-browser-");

    [TearDown]
    public void TearDown() => directory.Delete(true);

    private MainWindow CreateWindow() => new(new RecoveryStore(Path.Combine(directory.FullName, "drafts")),
        new RecentCatalogues(Path.Combine(directory.FullName, "recent.json")));

    private static string Example => Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json");

    [AvaloniaTest]
    public async Task BrowseFromParentToChildAndSearchAcrossGroups()
    {
        var window = CreateWindow();
        try
        {
            await window.OpenCatalogue(Example);
            window.Show();
            var browser = (CatalogueBrowser)window.DataContext!;
            var tree = window.FindControl<TreeView>("Tree")!;
            var list = window.FindControl<ListBox>("Strings")!;
            var wording = window.FindControl<TextBox>("Wording")!;
            var search = window.FindControl<TextBox>("Search")!;
            Assert.That(list.ItemCount, Is.EqualTo(5));
            Assert.That(wording.Text, Does.Contain("Welcome to my old tower"));
            Assert.That(wording.IsReadOnly, Is.False);
            var wizard = browser.Groups.Single().Children.First();
            tree.SelectedItem = wizard;
            Assert.That(list.ItemCount, Is.EqualTo(3));
            Assert.That(browser.Rows[1].Code, Is.EqualTo("worker_lesson.upside_down"));
            tree.SelectedItem = wizard.Children.Single();
            Assert.That(list.ItemCount, Is.EqualTo(2));
            Assert.That(browser.Rows[0].Code, Is.EqualTo("upside_down"));
            list.SelectedIndex = 1;
            Assert.That(wording.Text, Does.Contain("turn the apprentice"));
            search.Text = "INVENTORY.received";
            Assert.That(list.ItemCount, Is.EqualTo(1));
            Assert.That(wording.Text, Does.Contain("{quantity:int}"));
            search.Text = "No room";
            Assert.That(browser.SelectedRow?.Code, Is.EqualTo("inventory.full"));
            search.Text = "no such thing";
            Assert.That(list.ItemCount, Is.Zero);
            Assert.That(wording.Text, Is.Null.Or.Empty);
            search.Text = "";
            Assert.That(list.ItemCount, Is.EqualTo(2));
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public async Task FailedOpenKeepsTheCurrentCatalogue()
    {
        var window = CreateWindow();
        try
        {
            await window.OpenCatalogue(Example);
            var original = window.DataContext;
            await window.OpenCatalogue(Example + ".missing");
            Assert.That(window.DataContext, Is.SameAs(original));
            Assert.That(window.FindControl<TextBlock>("Message")!.Text, Does.Contain("Cannot open"));
        }
        finally { window.Close(); }
    }
}
