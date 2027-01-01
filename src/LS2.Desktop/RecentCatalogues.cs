using System.Text.Json;

namespace LS2.Desktop;

public sealed class RecentCatalogues(string file)
{
    private const int Limit = 10;
    private static readonly StringComparer Paths = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static RecentCatalogues Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LS2", "recent.json"));

    public IReadOnlyList<string> Read()
    {
        if (!File.Exists(file)) return [];
        try
        {
            var paths = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) ?? [];
            return paths.Where(path => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path))
                .Distinct(Paths).Take(Limit).ToArray();
        }
        catch (JsonException) { return []; }
    }

    public void Remember(string path)
    {
        // Read on every update so that files opened by another window are retained.
        var paths = Read().Prepend(Path.GetFullPath(path)).Distinct(Paths).Take(Limit).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(paths));
            File.Move(temporary, file, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public void Clear()
    {
        if (File.Exists(file)) File.Delete(file);
    }
}
