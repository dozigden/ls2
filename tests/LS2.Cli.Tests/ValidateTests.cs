namespace LS2.Cli.Tests;

public class ValidateTests
{
    [Test]
    public void AcceptsTheExample()
    {
        using var output = new StringWriter();
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "workshop.json");
        Assert.That(Program.Run(["validate", path], output, TextWriter.Null), Is.Zero);
        Assert.That(output.ToString(), Does.Contain("en-GB, 5 strings"));
    }

    [Test]
    public void ReportsTheFileKeyAndInvalidPlaceholder()
    {
        using var error = new StringWriter();
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                {"format":1,"language":"en","strings":{"items":{"count":{
                  "text":"{quantity:decimal}","updated":"2026-12-31T10:00:00Z"
                }}}}
                """);
            Assert.That(Program.Run(["validate", path], TextWriter.Null, error), Is.EqualTo(1));
            Assert.That(error.ToString(), Does.Contain(path).And.Contain("items.count").And.Contain("{quantity:decimal}"));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void MissingArgumentsPrintUsage()
    {
        using var error = new StringWriter();
        Assert.That(Program.Run(["validate"], TextWriter.Null, error), Is.EqualTo(2));
        Assert.That(error.ToString(), Does.Contain("Usage"));
    }
}
