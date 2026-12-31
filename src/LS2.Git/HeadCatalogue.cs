using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using LS2.Core;

namespace LS2.Git;

// A missing file in a repository is an empty baseline. Outside Git there is no comparison.
public sealed record HeadCatalogue(string? Blob, Catalogue? Catalogue)
{
    private static readonly HeadCatalogue Untracked = new(null, null);

    public static async Task<HeadCatalogue?> ReadAsync(string path, HeadCatalogue? cached = null)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var file = Path.GetFileName(path);
        var tree = await Run(directory, "--literal-pathspecs", "ls-tree", "-z", "HEAD", "--", file);
        if (tree.Exit != 0)
        {
            var repo = await Run(directory, "rev-parse", "--is-inside-work-tree");
            if (repo.Output.Trim() != "true") return null;
            var head = await Run(directory, "rev-parse", "--verify", "--quiet", "HEAD");
            if (head.Exit == 1) return Untracked; // No commits yet.
            throw new IOException(tree.Error);
        }
        if (tree.Output.Length == 0) return Untracked;

        // Read the exact blob we just looked up, even if HEAD moves between commands.
        var fields = tree.Output.Split('\t', 2)[0].Split(' ');
        if (fields.Length != 3 || fields[1] != "blob")
            throw new IOException("The committed path is not a file.");
        string blob = fields[2];
        if (cached?.Blob == blob) return cached;
        var content = await Run(directory, "cat-file", "blob", blob);
        if (content.Exit != 0) throw new IOException(content.Error);
        var json = content.Output;
        return new HeadCatalogue(blob, Catalogue.Parse(json.StartsWith('\uFEFF') ? json[1..] : json));
    }

    private static async Task<(int Exit, string Output, string Error)> Run(string directory, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false, true)
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        foreach (var variable in new[] { "GIT_DIR", "GIT_COMMON_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE" })
            info.Environment.Remove(variable);
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GIT_NO_LAZY_FETCH"] = "1";
        using var process = new Process { StartInfo = info };
        try { process.Start(); }
        catch (Win32Exception ex) { throw new IOException("Could not run Git.", ex); }
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw new IOException("Git did not respond in time.");
        }
        return (process.ExitCode, await output, (await error).Trim());
    }
}
