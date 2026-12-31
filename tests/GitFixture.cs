using System.Diagnostics;

namespace LS2.Tests;

internal sealed class GitFixture : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("ls2-git-");
    public string Root => folder.FullName;
    public string FileName => Path.Combine("sample data", "strings [1].json");
    public string CataloguePath => Path.Combine(Root, FileName);

    public GitFixture()
    {
        Run("init", "--quiet", "--initial-branch=trunk");
        Directory.CreateDirectory(Path.GetDirectoryName(CataloguePath)!);
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"), CataloguePath);
    }

    public string Run(params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = Root, UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GIT_")).ToArray())
            start.Environment.Remove(key);
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Root, "empty.config");
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        foreach (var arg in new[] { "--literal-pathspecs", "-c", "user.name=LS2 Tests",
                     "-c", "user.email=ls2@example.invalid" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.That(process.ExitCode, Is.Zero, error);
        return output;
    }

    public void Commit()
    {
        Run("add", "--", FileName);
        Run("commit", "--quiet", "-m", "Update test catalogue");
    }

    public void Dispose() => folder.Delete(recursive: true);
}
