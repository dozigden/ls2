using System.Security.Cryptography;
using System.Text;

namespace LS2.Core;

// A snapshot is the starting point for a save. Only replace it after a successful write.
public sealed class CatalogueFile
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly byte[] original;
    public string Path { get; }
    public Catalogue Catalogue { get; }
    public string? RetainedBackup { get; private init; }

    private CatalogueFile(string path, byte[] original, Catalogue catalogue)
    {
        Path = path;
        this.original = original;
        Catalogue = catalogue;
    }

    public static CatalogueFile Open(string path)
    {
        var fullPath = ResolvePath(path);
        return Read(fullPath, File.ReadAllBytes(fullPath));
    }

    // All aliases must watch, lock and replace the target, never the link itself.
    private static string ResolvePath(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var resolved = System.IO.Path.GetPathRoot(full)!;
        foreach (var part in full[resolved.Length..].Split(System.IO.Path.DirectorySeparatorChar))
        {
            resolved = System.IO.Path.Combine(resolved, part);
            if (File.GetAttributes(resolved).HasFlag(FileAttributes.ReparsePoint))
            {
                var target = Directory.Exists(resolved)
                    ? Directory.ResolveLinkTarget(resolved, returnFinalTarget: true)
                    : File.ResolveLinkTarget(resolved, returnFinalTarget: true);
                resolved = target?.FullName ?? throw new IOException($"Cannot resolve link '{resolved}'.");
            }
        }
        return resolved;
    }

    public CatalogueFile Refresh()
    {
        var bytes = File.ReadAllBytes(Path);
        return bytes.AsSpan().SequenceEqual(original) ? this : Read(Path, bytes);
    }

    private static CatalogueFile Read(string fullPath, byte[] bytes)
    {
        var json = Utf8.GetString(bytes);
        return new CatalogueFile(fullPath, bytes, Catalogue.Parse(json.StartsWith('\uFEFF') ? json[1..] : json));
    }

    public CatalogueFile Save(IReadOnlyDictionary<string, Wording> drafts, TimeProvider? clock = null) =>
        WithSaveLock(() => SaveLocked(drafts, clock ?? TimeProvider.System));

    // Lock the path across processes. A lock on the original file would stay on its
    // old inode when the atomic replacement publishes a new version.
    internal CatalogueFile WithSaveLock(Func<CatalogueFile> save)
    {
        var identity = OperatingSystem.IsWindows() ? Path.ToUpperInvariant() : Path;
        var name = "LS2-save-" + Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(identity)));
        using var mutex = new Mutex(false, name, new NamedWaitHandleOptions
        {
            CurrentSessionOnly = false,
            CurrentUserOnly = false
        });
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(3)))
                throw new IOException($"Another LS2 session is saving '{Path}'. Please retry.");
        }
        catch (AbandonedMutexException)
        {
            // The previous process exited. We now own the mutex and recheck the file below.
        }
        try { return save(); }
        finally { mutex.ReleaseMutex(); }
    }

    internal CatalogueFile SaveLocked(IReadOnlyDictionary<string, Wording> drafts, TimeProvider clock)
    {
        if (drafts.All(edit => Catalogue.Entries.TryGetValue(edit.Key, out var entry) && edit.Value == entry.Wording))
        {
            CheckForChanges();
            return this;
        }

        var edited = Catalogue.WithEdits(drafts, clock.GetUtcNow());
        var bytes = Utf8.GetBytes(edited.ToJson());
        var unique = $"{Path}.{Guid.NewGuid():N}";
        var temporary = unique + ".tmp";
        var backup = unique + ".bak";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(Path));
            CheckForChanges();
            // An editor outside LS2 may write between our final check and replacement.
            // Keep the displaced file until we know it is the snapshot we intended to replace.
            File.Replace(temporary, Path, backup);
        }
        finally
        {
            File.Delete(temporary);
        }
        try
        {
            if (MatchesOriginal(backup))
            {
                File.Delete(backup);
                return new CatalogueFile(Path, bytes, edited);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The save has already completed. Leave an unverifiable backup intact.
        }
        return new CatalogueFile(Path, bytes, edited) { RetainedBackup = backup };
    }

    private bool MatchesOriginal(string path) =>
        !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) &&
        File.ReadAllBytes(path).AsSpan().SequenceEqual(original);

    private void CheckForChanges()
    {
        if (!MatchesOriginal(Path))
            throw new IOException($"Catalogue changed on disk. Reload before saving '{Path}'.");
    }
}
