namespace LS2.Cli;

internal static class GeneratorNames
{
    public static string PascalCase(string segment, string key, string language)
    {
        var words = segment.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !char.IsLetter(words[0][0]) ||
            words.Any(word => !word.All(char.IsLetterOrDigit)))
            throw new FormatException($"{key}: cannot generate a {language} name from '{segment}'. Use letters, digits and underscores, starting with a letter.");
        return string.Concat(words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }
}
