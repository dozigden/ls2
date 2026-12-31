using System.Text;
using LS2.Core;

namespace LS2.Cli;

public static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is not ["validate", var path])
        {
            error.WriteLine("Usage: LS2.Cli validate <catalogue.json>");
            return 2;
        }

        try
        {
            var catalogue = CatalogueFile.Open(path).Catalogue;
            output.WriteLine($"{path}: valid ({catalogue.Language}, {catalogue.Entries.Count} strings)");
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            error.WriteLine($"{path}: {ex.Message}");
            return 1;
        }
    }
}
