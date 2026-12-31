using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LS2.Cli.Tests;

public class GenerateTests
{
    private static readonly string FileName = OperatingSystem.IsWindows()
        ? "my strings;%LS2_CURRENCY%.json" : "my strings;$LS2_CURRENCY.json";
    private DirectoryInfo folder = null!;
    private string Catalogue => Path.Combine(folder.FullName, FileName);
    private string Destination => Path.Combine(folder.FullName, "generated", "Ls.g.cs");

    [SetUp]
    public void SetUp()
    {
        folder = Directory.CreateTempSubdirectory("ls2-consumer-");
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json"), Catalogue);
    }

    [TearDown]
    public void TearDown() => folder.Delete(recursive: true);

    private void Add(string name, string text)
    {
        var root = JsonNode.Parse(File.ReadAllText(Catalogue))!;
        root["strings"]![name] = new JsonObject { ["text"] = text, ["updated"] = "2026-12-31T12:00:00Z" };
        File.WriteAllText(Catalogue, root.ToJsonString());
    }

    private void WriteProject()
    {
        File.WriteAllText(Path.Combine(folder.FullName, "Consumer.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <OutputType>Exe</OutputType>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                <NuGetAudit>false</NuGetAudit>
                <LS2Catalogue>{FileName}</LS2Catalogue>
              </PropertyGroup>
              <Import Project="$(LS2Tools)/LS2.targets" />
            </Project>
            """);
    }

    [Test]
    public async Task ConsumerBuildGeneratesCompilesAndRunsTheApiWithoutRuntimeDependencies()
    {
        WriteProject();
        // A shell that expands the catalogue path would silently pick this other file.
        File.Copy(Catalogue, Path.Combine(folder.FullName, "my strings;USD.json"));
        Add("quoted", "\"{{{class}}}\" \\ \n{数量:int} {class:string} {数量:int} 🧙");
        Add("to_string", "{{literal}}");
        File.WriteAllText(Path.Combine(folder.FullName, "Program.cs"), """"
            using System;
            Func<int, string, string> received = Ls.Inventory.Received;
            if (received(3, "iron") != "You have received 3 × iron.") throw new Exception("inventory");
            if (Ls.Inventory.Full("{x}") != "No room for **{x}**.") throw new Exception("markup");
            if (!Ls.Wizard.Greeting().Contains("\n\n")) throw new Exception("multiline");
            if (Ls.Wizard.WorkerLesson.UpsideDown() != "Ah. I appear to have given you the plans upside down.")
                throw new Exception("group");
            if (Ls.Quoted("A", 2) != "\"{A}\" \\ \n2 A 2 🧙") throw new Exception("escaping");
            if (Ls.ToString() != "{literal}") throw new Exception("literal");
            Console.WriteLine("Consumer passed");
            """");

        Assert.That(await Dotnet("run --configuration Release"), Does.Contain("Consumer passed"));
    }

    [Test]
    public async Task CatalogueIsWatchedAndIncludedInBuildChecks()
    {
        WriteProject();
        Assert.That(await Dotnet("watch --list"), Does.Contain(FileName));
        var result = await Dotnet("msbuild -nologo -getItem:UpToDateCheckInput,CustomAdditionalCompileInputs");
        var items = JsonNode.Parse(result)!["Items"]!;
        foreach (var item in new[] { "UpToDateCheckInput", "CustomAdditionalCompileInputs" })
            Assert.That(items[item]!.AsArray().Select(input => input!["Identity"]!.GetValue<string>()), Does.Contain(FileName));
    }

    private async Task<string> Dotnet(string arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = folder.FullName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment["LS2Tools"] = TestContext.CurrentContext.TestDirectory;
        start.Environment["LS2_CURRENCY"] = "USD";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
        return await output;
    }

    [Test]
    public void RecognisesTheExactHeaderAfterLineEndingConversion()
    {
        string[] args = ["generate", Catalogue, "--output", Destination];
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        File.WriteAllText(Destination, File.ReadAllText(Destination).ReplaceLineEndings("\r\n"));
        Add("updated", "Changed");
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        Assert.That(File.ReadAllText(Destination), Does.Contain("Updated()"));

        const string handwritten = "// <auto-generated by LS2 /> extra text\r\nclass Mine {}";
        File.WriteAllText(Destination, handwritten);
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.EqualTo(1));
        Assert.That(File.ReadAllText(Destination), Is.EqualTo(handwritten));
    }

    [Test]
    public void MetadataLimitCountsUtf8BytesAfterNameConversion()
    {
        Add(new string('a', 1023) + "_", "{" + new string('漢', 341) + "}");
        Assert.That(Program.Run(["generate", Catalogue, "--output", Destination], TextWriter.Null, TextWriter.Null), Is.Zero);
    }

    private static IEnumerable<TestCaseData> OversizedNames()
    {
        yield return new TestCaseData(new string('a', 1024), "Hello", "1024 UTF-8 bytes")
            .SetName("OversizedMemberLeavesPreviousOutputIntact");
        yield return new TestCaseData("too_long", "{" + new string('漢', 342) + "}", "1026 UTF-8 bytes")
            .SetName("OversizedParameterLeavesPreviousOutputIntact");
    }

    [TestCaseSource(nameof(OversizedNames))]
    [TestCase("bad-key", "Hello", "bad-key")]
    [TestCase("123", "Hello", "123")]
    [TestCase("ls", "Hello", "enclosing class")]
    [TestCase("Wizard", "Hello", "wizard")]
    [TestCase("invalid", "{count:float}", "{count:float}")]
    public void InvalidInputLeavesPreviousOutputIntact(string name, string text, string diagnostic)
    {
        string[] args = ["generate", Catalogue, "--output", Destination];
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        var previous = File.ReadAllBytes(Destination);
        Add(name, text);
        using var error = new StringWriter();
        Assert.That(Program.Run(args, TextWriter.Null, error), Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(Catalogue).And.Contain(name).And.Contain(diagnostic));
        Assert.That(File.ReadAllBytes(Destination), Is.EqualTo(previous));
    }

    [Test]
    public void RegeneratesOnlyWhenSourceChanges()
    {
        string[] args = ["generate", Catalogue, "--language", "csharp", "--output", Destination];
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        File.SetLastWriteTimeUtc(Destination, DateTime.UtcNow.AddDays(-1));
        var time = File.GetLastWriteTimeUtc(Destination);
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        Assert.That(File.GetLastWriteTimeUtc(Destination), Is.EqualTo(time));
        Add("new_key", "new text");
        Assert.That(Program.Run(args, TextWriter.Null, TextWriter.Null), Is.Zero);
        Assert.That(File.ReadAllText(Destination), Does.Contain("NewKey()").And.Contain("new text"));
    }

    [Test]
    public void CannotOverwriteTheCatalogueOrHandwrittenSource()
    {
        var source = Path.Combine(folder.FullName, "Ls.cs");
        File.WriteAllText(source, "public class Ls {}");
        foreach (var path in new[] { Catalogue, source })
        {
            var before = File.ReadAllBytes(path);
            using var error = new StringWriter();
            Assert.That(Program.Run(["generate", Catalogue, "--output", path], TextWriter.Null, error), Is.EqualTo(1));
            Assert.That(error.ToString(), Does.Contain(path));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }
    }

    [Test]
    public void MissingOutputOrUnsupportedLanguagePrintsUsage()
    {
        Assert.That(Program.Run(["generate", Catalogue], TextWriter.Null, TextWriter.Null), Is.EqualTo(2));
        Assert.That(Program.Run(["generate", Catalogue, "--language", "unknown", "--output", Destination],
            TextWriter.Null, TextWriter.Null), Is.EqualTo(2));
        Assert.That(File.Exists(Destination), Is.False);
    }
}
