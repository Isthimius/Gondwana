using Spectre.Console.Cli;

namespace Gondwana.Cli.Catalog;

internal sealed class CatalogConfiguration(IConfigurator configurator, CommandCatalog catalog)
{
    internal CatalogRegistration AddCommand<T>(string name) where T : class, ICommand =>
        new(configurator.AddCommand<T>(name), catalog.Add(typeof(T), name));

    internal void AddBranch(string name, Action<CatalogBranch> configure)
    {
        configurator.AddBranch(name, branch => configure(new(branch, catalog, name)));
    }
}

internal sealed class CatalogBranch(
    IConfigurator<CommandSettings> configurator,
    CommandCatalog catalog,
    string path)
{
    private string _description = "";

    internal void SetDescription(string description)
    {
        configurator.SetDescription(description);
        _description = description;
        catalog.AddGroup(path, description);
    }

    internal CatalogRegistration AddCommand<T>(string name, params string[] alternateSpellings)
        where T : class, ICommand, ICommandLimiter<CommandSettings>
    {
        var command = configurator.AddCommand<T>(name);

        foreach (var spelling in alternateSpellings)
            command.WithAlias(spelling);

        return new(command, catalog.Add(typeof(T), $"{path} {name}"));
    }

    internal CatalogRegistration SetDefaultCommand<T>() where T : class, ICommand, ICommandLimiter<CommandSettings>
    {
        configurator.SetDefaultCommand<T>();
        var entry = catalog.Add(typeof(T), path, isDefault: true);
        entry.Description = _description;
        return new(null, entry);
    }
}

internal sealed class CatalogRegistration(ICommandConfigurator? configurator, CatalogEntry entry)
{
    internal CatalogRegistration WithDescription(string description)
    {
        configurator?.WithDescription(description);
        entry.Description = description;
        return this;
    }

    internal CatalogRegistration WithExample(params string[] args)
    {
        configurator?.WithExample(args);
        entry.Examples.Add(args);
        return this;
    }

    internal CatalogRegistration WithData(object data)
    {
        configurator?.WithData(data);
        return this;
    }

    internal CatalogRegistration WithAliasOf(string path)
    {
        entry.AliasOf = path;
        return this;
    }

    internal CatalogRegistration WithEffect(string effect, bool studioAllowed, string? option = null, bool? whenPresent = null)
    {
        entry.Effect = effect;
        entry.StudioAllowed = studioAllowed;
        entry.EffectOption = option;
        entry.EffectWhenPresent = whenPresent;
        return this;
    }

    internal CatalogRegistration WithHint(
        string name,
        string kind,
        bool required = false,
        string[]? extensions = null,
        string[]? choices = null,
        bool sensitive = false,
        string? archiveParameter = null,
        string? entryType = null,
        string? entryTypeParameter = null)
    {
        var parameter = entry.Arguments.Concat(entry.Options)
            .Single(p => p.Name == name || p.Aliases.Contains(name));
        parameter.Kind = kind;
        parameter.Required |= required;
        parameter.Extensions = extensions ?? parameter.Extensions;
        parameter.Choices = choices ?? parameter.Choices;
        parameter.Sensitive |= sensitive;
        parameter.ArchiveParameter = archiveParameter;
        parameter.EntryType = entryType;
        parameter.EntryTypeParameter = entryTypeParameter;

        if (parameter.Sensitive)
            parameter.DefaultValue = null;

        return this;
    }
}
