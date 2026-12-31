using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace LS2.Core;

public sealed record Wording(string Text, string? Description = null);

public sealed record Entry(string Key, Wording Wording, DateTimeOffset Updated,
    IReadOnlyDictionary<string, ParameterType> Parameters);

public sealed class Catalogue
{
    private static readonly JsonSerializerOptions Layout = new()
    {
        WriteIndented = true,
        MaxDepth = 256,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    // Keep the source tree private to retain empty groups, ordering and timestamp spelling.
    private readonly JsonObject root;
    public string Language { get; }
    public IReadOnlyDictionary<string, Entry> Entries { get; }

    private Catalogue(JsonObject root)
    {
        this.root = root;
        if (root["format"] is not JsonValue version || !version.TryGetValue<int>(out var value) || value != 1)
            throw new FormatException("Expected catalogue format 1.");
        Language = RequiredString(root, "language", "catalogue");
        if (string.IsNullOrWhiteSpace(Language))
            throw new FormatException("Expected a non-empty language tag.");
        if (root["strings"] is not JsonObject group)
            throw new FormatException("Expected a strings object.");

        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        ReadGroup(group, "", entries);
        Entries = entries.AsReadOnly();
    }

    public static Catalogue Parse(string json)
    {
        try
        {
            var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 256
            });
            return new Catalogue(node as JsonObject ?? throw new FormatException("Expected a catalogue object."));
        }
        // System.Text.Json defers decoding escaped strings until their values are read.
        // A broken surrogate pair then raises InvalidOperationException.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new FormatException($"Invalid JSON: {ex.Message}", ex);
        }
    }

    private static void ReadGroup(JsonObject group, string prefix, Dictionary<string, Entry> entries)
    {
        foreach (var (name, node) in group)
        {
            if (name.Length == 0 || name.Contains('.'))
                throw new FormatException($"Invalid name '{name}' in group '{prefix}'. Names cannot be empty or contain dots.");
            var key = prefix.Length == 0 ? name : $"{prefix}.{name}";
            if (node is not JsonObject child)
                throw new FormatException($"{key}: expected an entry or group.");

            // A group can itself have a child named "text".
            if (child["text"] is not JsonValue)
            {
                ReadGroup(child, key, entries);
                continue;
            }

            foreach (var field in child)
                if (field.Key is not ("text" or "description" or "updated"))
                    throw new FormatException($"{key}: unexpected entry field '{field.Key}'.");

            var text = RequiredString(child, "text", key);
            var description = child.ContainsKey("description") ? RequiredString(child, "description", key) : null;
            var timestamp = RequiredString(child, "updated", key);
            if (!timestamp.EndsWith('Z') && !timestamp.EndsWith("+00:00", StringComparison.Ordinal)
                || !DateTimeOffset.TryParseExact(timestamp, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var updated))
                throw new FormatException($"{key}: expected a UTC timestamp for 'updated'.");

            entries.Add(key, new Entry(key, new Wording(text, description), updated, Parameters.Parse(key, text)));
        }
    }

    private static string RequiredString(JsonObject node, string field, string key) =>
        node[field] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text : throw new FormatException($"{key}: expected a string for '{field}'.");

    // Apply final drafts against the saved snapshot, so typing and undo never stamp entries.
    public Catalogue WithEdits(IReadOnlyDictionary<string, Wording> drafts, DateTimeOffset savedAt)
    {
        var copy = root.DeepClone().AsObject();
        foreach (var (key, draft) in drafts)
        {
            if (!Entries.TryGetValue(key, out var original))
                throw new KeyNotFoundException($"Cannot edit missing entry '{key}'.");
            if (draft == original.Wording) continue;

            var node = copy["strings"]!.AsObject();
            foreach (var part in key.Split('.'))
                node = node[part]!.AsObject();
            if (draft.Text != original.Wording.Text)
            {
                node["text"] = draft.Text;
                node["updated"] = savedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            }
            if (draft.Description is null) node.Remove("description");
            else node["description"] = draft.Description;
        }
        return new Catalogue(copy);
    }

    public string ToJson() => root.ToJsonString(Layout) + "\n";
}
