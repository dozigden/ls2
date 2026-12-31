using System.Text.RegularExpressions;

namespace LS2.Core;

public enum ParameterType { String, Int }

public readonly record struct Placeholder(int Start, int Length, string Name, ParameterType Type);

public static partial class Parameters
{
    [GeneratedRegex(@"^\{(?<name>[\p{L}_][\p{L}\p{Nd}_]*)(?::(?<type>string|int))?\}$")]
    private static partial Regex Declaration();

    public static IReadOnlyDictionary<string, ParameterType> Parse(string key, string text)
    {
        var types = new Dictionary<string, ParameterType>(StringComparer.Ordinal);
        foreach (var part in Scan(key, text))
        {
            if (types.TryGetValue(part.Name, out var previous) && previous != part.Type)
                throw new FormatException($"{key}: conflicting parameter types for '{part.Name}' at '{text.Substring(part.Start, part.Length)}'.");
            types[part.Name] = part.Type;
        }
        return types.AsReadOnly();
    }

    public static IEnumerable<Placeholder> Scan(string key, string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('{' or '}')) continue;
            if (i + 1 < text.Length && text[i + 1] == text[i])
            {
                i++; // A doubled brace is literal.
                continue;
            }

            int end = text.IndexOf('}', i);
            if (text[i] == '}' || end < 0)
                throw new FormatException($"{key}: unmatched '{text[i]}' at character {i + 1}.");

            string token = text[i..(end + 1)];
            var match = Declaration().Match(token);
            if (!match.Success)
                throw new FormatException($"{key}: invalid placeholder '{token}'. Use a name and optionally :string or :int.");

            string name = match.Groups["name"].Value;
            var type = match.Groups["type"].Value == "int" ? ParameterType.Int : ParameterType.String;
            yield return new Placeholder(i, token.Length, name, type);
            i = end;
        }
    }
}
