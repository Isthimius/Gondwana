using System.ComponentModel;
using System.Reflection;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Catalog;

internal sealed record CatalogDocument(
    int SchemaVersion,
    string CliVersion,
    IReadOnlyList<CatalogGroup> Groups,
    IReadOnlyList<CatalogEntry> Commands);

internal sealed record CatalogGroup(string Name, string Description);

internal sealed class CatalogEntry
{
    public required string Name { get; init; }
    public string Description { get; set; } = "";
    public bool IsDefault { get; init; }
    public string? AliasOf { get; set; }
    public string Effect { get; set; } = "unknown";
    public bool StudioAllowed { get; set; }
    public string? EffectOption { get; set; }
    public bool? EffectWhenPresent { get; set; }
    public List<string[]> Examples { get; } = [];
    public required IReadOnlyList<CatalogParameter> Arguments { get; init; }
    public required IReadOnlyList<CatalogParameter> Options { get; init; }
}

internal sealed class CatalogParameter
{
    public required string Name { get; init; }
    public required string Template { get; init; }
    public int? Position { get; init; }
    public string[] Aliases { get; init; } = [];
    public string Description { get; init; } = "";
    public bool Required { get; set; }
    public bool TakesValue { get; init; }
    public bool ValueOptional { get; init; }
    public bool Repeatable { get; init; }
    public string ValueType { get; init; } = "string";
    public object? DefaultValue { get; set; }
    public string Kind { get; set; } = "value";
    public string[] Extensions { get; set; } = [];
    public string[] Choices { get; set; } = [];
    public bool Sensitive { get; set; }
    public string? ArchiveParameter { get; set; }
    public string? EntryType { get; set; }
    public string? EntryTypeParameter { get; set; }
}

/// <summary>Metadata captured at the same registration sites as executable commands.</summary>
internal sealed class CommandCatalog
{
    private readonly List<CatalogEntry> _commands = [];
    private readonly List<CatalogGroup> _groups = [];

    internal CatalogEntry Add(Type command, string path, bool isDefault = false)
    {
        var parameters = ReadParameters(command);
        var entry = new CatalogEntry
        {
            Name = path,
            IsDefault = isDefault,
            Arguments = parameters.Where(p => p.Position.HasValue).OrderBy(p => p.Position).ToArray(),
            Options = parameters.Where(p => !p.Position.HasValue).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray()
        };
        _commands.Add(entry);
        return entry;
    }

    internal void AddGroup(string path, string description)
    {
        _groups.Add(new(path, description));
    }

    internal CatalogDocument Build()
    {
        var assembly = typeof(CommandCatalog).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? assembly.GetName().Version?.ToString()
                      ?? "unknown";
        return new(
            1,
            version,
            _groups.OrderBy(g => g.Name, StringComparer.Ordinal).ToArray(),
            _commands.OrderBy(c => c.Name, StringComparer.Ordinal).ToArray());
    }

    private static List<CatalogParameter> ReadParameters(Type command)
    {
        var settings = FindSettings(command);
        var parameters = new List<CatalogParameter>();

        if (settings is null)
            return parameters;

        foreach (var property in settings.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var argument = property.GetCustomAttribute<CommandArgumentAttribute>();
            var option = property.GetCustomAttribute<CommandOptionAttribute>();

            if (argument is null && option is null)
                continue;

            if (option?.IsHidden == true)
                continue;

            // Read the original declared template rather than reverse-engineering formatted help.
            var attribute = property.CustomAttributes.Single(a =>
                a.AttributeType == typeof(CommandArgumentAttribute) ||
                a.AttributeType == typeof(CommandOptionAttribute));
            var template = (string)attribute.ConstructorArguments[argument is null ? 0 : 1].Value!;
            int? position = argument is null ? null : (int)attribute.ConstructorArguments[0].Value!;
            string[] aliases = option is null
                ? []
                : option.LongNames.Select(n => "--" + n.TrimStart('-'))
                    .Concat(option.ShortNames.Select(n => "-" + n.TrimStart('-'))).ToArray();
            var name = argument is null ? aliases[0] : template.Trim('<', '>', '[', ']');
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var repeatable = type.IsArray;

            if (repeatable)
                type = type.GetElementType()!;

            bool sensitive = aliases.Contains("--password", StringComparer.OrdinalIgnoreCase);
            var parameter = new CatalogParameter
            {
                Name = name,
                Template = template,
                Position = position,
                Aliases = aliases,
                Description = property.GetCustomAttribute<DescriptionAttribute>()?.Description ?? "",
                Required = argument is not null ? template.StartsWith('<') : option!.IsRequired,
                TakesValue = argument is not null || type != typeof(bool),
                ValueOptional = option?.ValueIsOptional == true,
                Repeatable = repeatable,
                ValueType = type == typeof(bool) ? "boolean" : type.IsEnum ? "enum" : type == typeof(string) ? "string" : type.Name,
                Choices = type.IsEnum ? Enum.GetNames(type) : [],
                DefaultValue = sensitive ? null : property.GetCustomAttribute<DefaultValueAttribute>()?.Value,
                Sensitive = sensitive,
                Kind = sensitive ? "secret" : type == typeof(bool) ? "flag" : "value"
            };
            parameters.Add(parameter);
        }

        return parameters;
    }

    private static Type? FindSettings(Type command)
    {
        for (Type? type = command; type is not null; type = type.BaseType)
        {
            if (!type.IsGenericType)
                continue;

            var generic = type.GetGenericTypeDefinition();

            if (generic == typeof(Command<>) || generic == typeof(AsyncCommand<>))
                return type.GetGenericArguments()[0];
        }

        return null;
    }
}
