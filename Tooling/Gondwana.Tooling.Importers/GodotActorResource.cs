using static Gondwana.Tooling.Importers.GodotTilesetImporter;

namespace Gondwana.Tooling.Importers;

/// <summary>Resolves animation resources in the file that owns each local resource ID.</summary>
internal sealed class GodotActorResourceFile(string path, IReadOnlyList<GodotResourceSection> sections, ImportPlan plan)
{
    private readonly Dictionary<string, GodotResourceSection> _sub = Index(sections, "sub_resource");
    private readonly Dictionary<string, GodotResourceSection> _external = Index(sections, "ext_resource");

    private static Dictionary<string, GodotResourceSection> Index(IReadOnlyList<GodotResourceSection> entries, string kind) =>
        entries.Where(s => s.Kind == kind).ToDictionary(s => ResourceId(Get(s.Attributes, "id")), StringComparer.Ordinal);

    internal static string Name(string value) => GodotTextResource.String(value.Trim().TrimStart('&'));

    internal static string Type(GodotResourceSection section) => Name(Get(section.Attributes, "type", "\"\""));

    internal string ExternalPath(string reference, params string[] types)
    {
        var section = Lookup(_external, Reference(reference, "ExtResource"), types);
        string resolved = ResolvePath(path, Name(Get(section.Attributes, "path")));
        plan.Dependencies.Add(resolved);
        return resolved;
    }

    internal (GodotActorResourceFile File, GodotResourceSection Section) Resolve(string reference, string type)
    {
        if (reference.StartsWith("SubResource(", StringComparison.Ordinal))
            return (this, Lookup(_sub, Reference(reference, "SubResource"), [type]));

        return ReadExternal(ExternalPath(reference, type), type);
    }

    internal (GodotActorResourceFile File, GodotResourceSection Section) ReadExternal(string external, string type)
    {
        if (!string.Equals(Path.GetExtension(external), ".tres", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Expected a text {type} resource at '{external}'.");

        var parsed = GodotTextResource.Parse(File.ReadAllText(external));

        if (parsed.Count == 0 || parsed[0].Kind != "gd_resource" || Type(parsed[0]) != type ||
            parsed.Count(s => s.Kind == "resource") != 1)
            throw new InvalidDataException($"Expected one {type} in '{external}'.");

        return (new(external, parsed, plan), parsed.Single(s => s.Kind == "resource"));
    }

    private static GodotResourceSection Lookup(Dictionary<string, GodotResourceSection> resources, string id, string[] types)
    {
        if (!resources.TryGetValue(id, out var section) || !types.Contains(Type(section), StringComparer.Ordinal))
            throw new InvalidDataException($"Expected {string.Join(" or ", types)} resource '{id}'.");

        return section;
    }

    // Godot arrays and dictionaries may contain quoted names with commas and nested Variant constructors.
    internal static string[] Items(string raw, char opening, char closing)
    {
        raw = raw.Trim();

        if (raw.Length < 2 || raw[0] != opening || raw[^1] != closing)
            throw new InvalidDataException($"Expected a Godot {opening}…{closing} value.");

        return Split(raw[1..^1], ',');
    }

    internal static Dictionary<string, string> Fields(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var item in Items(raw, '{', '}'))
        {
            string[] pair = Split(item, ':');

            if (pair.Length != 2 || !result.TryAdd(Name(pair[0]), pair[1]))
                throw new InvalidDataException($"Invalid Godot dictionary entry '{item}'.");
        }

        return result;
    }

    private static string[] Split(string text, char separator)
    {
        var parts = new List<string>();
        int start = 0, depth = 0;
        bool quoted = false;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];

            if (quoted && ch == '\\')
                i++;
            else if (ch == '"')
                quoted = !quoted;
            else if (!quoted)
            {
                if (ch is '(' or '[' or '{')
                    depth++;
                else if (ch is ')' or ']' or '}')
                    depth--;
                else if (ch == separator && depth == 0)
                {
                    parts.Add(text[start..i].Trim());
                    start = i + 1;
                }
            }
        }

        if (quoted || depth != 0)
            throw new InvalidDataException("Malformed Godot value.");

        if (!string.IsNullOrWhiteSpace(text[start..]))
            parts.Add(text[start..].Trim());

        return parts.ToArray();
    }

    internal static string NodePath(string raw)
    {
        const string prefix = "NodePath(";

        if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith(')'))
            throw new InvalidDataException($"Expected a relative NodePath, got '{raw}'.");

        return Name(raw[prefix.Length..^1]);
    }

    internal static string JoinNode(string parent, string relative)
    {
        if (relative.StartsWith('/') || relative.StartsWith('%'))
            throw new InvalidDataException($"Unsupported scene node path '{relative}'.");

        var parts = new List<string>();

        foreach (var part in (parent + "/" + relative).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;

            if (part == "..")
            {
                if (parts.Count == 0)
                    throw new InvalidDataException($"Node path '{relative}' escapes the actor scene.");

                parts.RemoveAt(parts.Count - 1);
            }
            else
                parts.Add(part);
        }

        return string.Join('/', parts);
    }
}
