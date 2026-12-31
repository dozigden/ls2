using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LS2.Core;

namespace LS2.Desktop;

public sealed class RecoveryStore(string directory)
{
    public static RecoveryStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LS2", "Recovery"));

    public RecoveryCopy Open(string path, bool recover = true)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        if (recover && Directory.Exists(directory))
        {
            // Include the original path-only filename for drafts saved by earlier builds.
            var candidates = new DirectoryInfo(directory).GetFiles($"{id}*.json")
                .OrderByDescending(file => file.LastWriteTimeUtc);
            foreach (var file in candidates)
            {
                var copy = new RecoveryCopy(file.FullName);
                if (copy.TryClaim()) return copy;
                copy.Dispose();
            }
        }
        return new RecoveryCopy(Path.Combine(directory, $"{id}.{Guid.NewGuid():N}.json"));
    }
}

// The lease survives atomic replacements of the draft. The OS releases it on a crash.
// Disposing the lease never discards work. Only the owner can explicitly clear its draft.
public sealed class RecoveryCopy : IDisposable
{
    private readonly string location;
    private FileStream? lease;

    internal RecoveryCopy(string location) => this.location = location;

    private FileStream Acquire() => new(location + ".lock", FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    internal bool TryClaim()
    {
        try { lease = Acquire(); }
        catch (IOException) { return false; } // Another window owns this draft.
        return File.Exists(location);
    }

    public Dictionary<string, Draft>? Read()
    {
        if (lease == null) return null;
        var drafts = JsonSerializer.Deserialize<Dictionary<string, Draft>>(File.ReadAllBytes(location));
        if (drafts is null || drafts.Any(pair => pair.Value?.Original?.Text is null || pair.Value.Value?.Text is null))
            throw new JsonException("Invalid recovery data.");
        return drafts;
    }

    public void Write(EditSession session)
    {
        if (!session.IsDirty)
        {
            Clear();
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(location)!);
        lease ??= Acquire();
        string temp = location + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(session.Drafts));
            File.Move(temp, location, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public void Clear()
    {
        if (lease == null) return;
        File.Delete(location);
        Dispose();
    }

    public void Dispose()
    {
        lease?.Dispose();
        lease = null;
    }
}
