using Spectre.Console;

namespace Gondwana.Cli.Commands.Definitions;

/// <summary>Consistent console presentation for native definition inspection.</summary>
internal static class DefinitionConsole
{
    internal static void Heading(string title)
    {
        AnsiConsole.MarkupLine($"[bold cyan]{Markup.Escape(title)}[/]");
    }

    internal static Table Table(params string[] columns)
    {
        var table = new Table().Border(TableBorder.Rounded).BorderColor(Color.Grey);

        foreach (var column in columns)
            table.AddColumn($"[bold]{Markup.Escape(column)}[/]");

        return table;
    }

    internal static void Row(Table table, params object?[] values)
    {
        table.AddRow(values.Select(value => Markup.Escape(value?.ToString() ?? "—")).ToArray());
    }

    internal static void Write(Table table)
    {
        AnsiConsole.Write(table);
    }

    internal static void Summary(params (string Name, object? Value)[] properties)
    {
        var table = Table("Property", "Value");

        foreach (var (name, value) in properties)
            Row(table, name, value);

        Write(table);
    }

    internal static void Error(string error)
    {
        AnsiConsole.MarkupLine($"[red]Fail:[/] {Markup.Escape(error)}");
    }

    internal static void Result(bool valid, int count)
    {
        if (valid)
            AnsiConsole.MarkupLine($"[green]OK:[/] {count} definition(s) validated.");
        else
            AnsiConsole.MarkupLine("[red]Validation failed.[/]");
    }
}
