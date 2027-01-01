using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LS2.Core;

namespace LS2.Desktop;

public partial class MainWindow : Window
{
    private readonly RecoveryStore recovery;
    private readonly RecentCatalogues recent;
    private RecoveryCopy? activeRecovery;
    private readonly DispatcherTimer backupTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    // A commit can move HEAD without writing the catalogue or raising a file event.
    private readonly DispatcherTimer gitTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private CatalogueBrowser? Browser => DataContext as CatalogueBrowser;
    private CatalogueMonitor? monitor;
    private bool prompting;
    private bool closing;

    public MainWindow() : this(RecoveryStore.Default, RecentCatalogues.Default) { }

    public MainWindow(RecoveryStore recovery, RecentCatalogues recent)
    {
        this.recovery = recovery;
        this.recent = recent;
        InitializeComponent();
        AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
        backupTimer.Tick += (_, _) => WriteBackup();
        gitTimer.Tick += (_, _) => CheckHead();
        Activated += (_, _) =>
        {
            Browser?.Synchronize();
            CheckHead();
        };
        Wording.LostFocus += (_, _) => Browser?.Session.EndTyping();
        Description.LostFocus += (_, _) => Browser?.Session.EndTyping();
        Closed += (_, _) => Detach();
    }

    private async void CheckHead()
    {
        if (Browser is not { } browser) return;
        await browser.RefreshHeadAsync();
        if (!IsVisible || Browser != browser) return;
        if (browser.CanCompare) gitTimer.Start();
        else gitTimer.Stop();
    }

    private void Detach()
    {
        monitor?.Dispose();
        monitor = null;
        activeRecovery?.Dispose();
        activeRecovery = null;
        backupTimer.Stop();
        gitTimer.Stop();
        if (Browser != null) Browser.DraftsChanged -= ScheduleBackup;
    }

    private void ScheduleBackup()
    {
        if (Browser?.Session.IsDirty == true) backupTimer.Start();
        else WriteBackup();
    }

    private void WriteBackup()
    {
        backupTimer.Stop();
        if (Browser == null) return;
        try { activeRecovery?.Write(Browser.Session); }
        catch (Exception ex) when (IsFileError(ex)) { Report($"Cannot update recovery copy. {ex.Message}"); }
    }

    private void Report(string message)
    {
        Message.Text = message;
        Message.IsVisible = true;
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or JsonException;

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.O)
        {
            e.Handled = true;
            OpenClicked(this, e);
            return;
        }
        if (Browser is not { } browser) return;
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S)
        {
            e.Handled = true;
            Save(browser);
            return;
        }
        if (Search.IsFocused) return;
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.Z or Key.Y ||
            e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Z)
        {
            e.Handled = true;
            browser.ApplyHistory(e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
    }

    private bool Save(CatalogueBrowser browser)
    {
        if (!browser.Synchronize(save: true)) return false;
        if (browser.Session.File.RetainedBackup is not { } backup) return true;
        Report($"Saved. Another writer may have changed the file during save. Review the previous copy at {backup}");
        return false; // Keep the window open so the author sees the backup location.
    }

    private void SaveClicked(object? sender, RoutedEventArgs args)
    {
        if (Browser != null) Save(Browser);
    }
    private void UndoClicked(object? sender, RoutedEventArgs args) => Browser?.ApplyHistory(false);
    private void RedoClicked(object? sender, RoutedEventArgs args) => Browser?.ApplyHistory(true);

    private async void OpenClicked(object? sender, RoutedEventArgs args)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open catalogue",
            FileTypeFilter = [new FilePickerFileType("JSON catalogue") { Patterns = ["*.json"] }, FilePickerFileTypes.All]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            await OpenCatalogue(path);
    }

    private void RecentClicked(object? sender, RoutedEventArgs args)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var items = menu.Items;
        try
        {
            foreach (var path in recent.Read()) items.Add(RecentItem(path));
            if (items.Count == 0)
                items.Add(new MenuItem { Header = "No recent catalogues", IsEnabled = false });
            else
            {
                items.Add(new Separator());
                var clear = new MenuItem { Header = "Clear recent catalogues" };
                clear.Click += (_, _) =>
                {
                    try { recent.Clear(); }
                    catch (Exception ex) when (IsFileError(ex)) { Report($"Cannot clear recent catalogues. {ex.Message}"); }
                };
                items.Add(clear);
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            items.Add(new MenuItem { Header = "Recent catalogues unavailable", IsEnabled = false });
            Report($"Cannot read recent catalogues. {ex.Message}");
        }
        FlyoutBase.SetAttachedFlyout(RecentButton, menu);
        FlyoutBase.ShowAttachedFlyout(RecentButton);
    }

    private MenuItem RecentItem(string path)
    {
        var name = Path.GetFileName(path);
        var header = new TextBlock
        {
            MaxWidth = Math.Clamp(Bounds.Width - 200, 400, 690),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(8, 3),
            Inlines = new InlineCollection
            {
                new Run(path[..^name.Length]) { FontWeight = FontWeight.SemiBold },
                new Run(name)
            }
        };
        var item = new MenuItem { Header = header };
        AutomationProperties.SetName(item, path);
        item.Click += async (_, _) => await OpenCatalogue(path);
        return item;
    }

    private void Remember(string path)
    {
        try { recent.Remember(path); }
        catch (Exception ex) when (IsFileError(ex)) { Report($"Cannot update recent catalogues. {ex.Message}"); }
    }

    private async void ReloadClicked(object? sender, RoutedEventArgs args)
    {
        if (Browser != null) await OpenCatalogue(Browser.Session.File.Path, reload: true);
    }

    private async Task<bool> CanLeave(bool reload)
    {
        if (Browser is not { Session.IsDirty: true } browser) return true;
        var path = browser.Session.File.Path;
        var choice = reload
            ? await Prompt.Ask(this, "Reload catalogue", $"Discard all unsaved edits and reload {path} from disk?", "Discard and reload", false)
            : await Prompt.Ask(this, "Unsaved changes", $"Save your changes to {path}?", "Save", true);
        if (choice == Choice.Cancel) return false;
        if (!reload && choice == Choice.Accept) return Save(browser);
        return true;
    }

    public async Task OpenCatalogue(string path, bool reload = false)
    {
        if (prompting) return;
        prompting = true;
        RecoveryCopy? pending = null;
        try
        {
            var file = CatalogueFile.Open(path);
            var previous = Browser?.Session;
            var same = file.Path == previous?.File.Path;
            if (same && !reload)
            {
                if (Browser!.Synchronize()) Remember(file.Path);
                return;
            }
            if (!await CanLeave(reload)) return;

            Dictionary<string, Draft>? restore = null;
            pending = recovery.Open(file.Path, recover: !same);
            if (pending.Read() is { Count: > 0 } drafts)
            {
                var choice = await Prompt.Ask(this, "Recover unsaved changes",
                    $"A recovery copy exists for {file.Path}. Restore the unsaved edits?", "Restore", true);
                if (choice == Choice.Cancel) return;
                if (choice == Choice.Accept) restore = drafts;
                else pending.Clear();
            }

            var session = new EditSession(file.Refresh());
            if (restore != null) session.Restore(restore);
            var browser = new CatalogueBrowser(session);
            if (previous?.IsDirty == true) activeRecovery?.Clear();
            Detach();
            activeRecovery = pending;
            pending = null;
            DataContext = browser;
            browser.DraftsChanged += ScheduleBackup;
            Message.IsVisible = false;
            Remember(file.Path);
            if (restore != null) ScheduleBackup();
            try { monitor = new CatalogueMonitor(file.Path, () => browser.Synchronize()); }
            catch (Exception ex) when (IsFileError(ex))
            {
                Report($"Cannot watch for changes. LS2 will still check on focus and save. {ex.Message}");
            }
            browser.Synchronize();
            CheckHead();
        }
        catch (Exception ex) when (IsFileError(ex)) { Report($"Cannot open {path}. {ex.Message}"); }
        finally
        {
            pending?.Dispose();
            prompting = false;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || closing) return;
        if (prompting) { e.Cancel = true; return; }
        if (Browser is not { Session.IsDirty: true } browser) return;
        e.Cancel = true;
        prompting = true;
        try
        {
            if (!await CanLeave(false)) return;
            if (browser.Session.IsDirty) activeRecovery?.Clear();
            closing = true;
            Close();
        }
        catch (Exception ex) when (IsFileError(ex)) { Report(ex.Message); }
        finally { prompting = false; }
    }
}
