using System.Xml.Linq;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands;

internal sealed class InfoCommand : Command
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        var directory = Directory.GetCurrentDirectory();

        if (GameSolution.Find(directory) is { } game)
        {
            var result = 0;

            foreach (var project in game.Projects)
                result |= ShowProject(project);

            return result;
        }

        var csproj = FindCsproj(directory);

        if (csproj is null)
        {
            AnsiConsole.MarkupLine("[red]No .csproj file found in the current directory.[/]");
            return 1;
        }

        return ShowProject(csproj);
    }

    private static int ShowProject(string csproj)
    {
        XDocument doc;

        try
        {
            doc = XDocument.Load(csproj);
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Failed to read project file: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        var projectName = Path.GetFileNameWithoutExtension(csproj);
        var framework = GetProperty(doc, "TargetFramework") ?? GetProperty(doc, "TargetFrameworks") ?? "unknown";
        var gondwanaVer = GetGondwanaVersion(doc);
        var adapters = GetGondwanaAdapters(doc, csproj);
        var assetFiles = FindAssetFiles(Path.GetDirectoryName(csproj)!, doc);
        var host = DetectHost(adapters);

        AnsiConsole.MarkupLine($"[bold]Project:[/]    {Markup.Escape(projectName)}");
        AnsiConsole.MarkupLine($"[bold]Framework:[/]  {Markup.Escape(framework)}");

        if (!string.IsNullOrWhiteSpace(host))
            AnsiConsole.MarkupLine($"[bold]Host:[/]       {Markup.Escape(host)}");

        AnsiConsole.MarkupLine(
            $"[bold]Gondwana:[/]   {(gondwanaVer is not null ? Markup.Escape(gondwanaVer) : "[dim]not referenced[/]")}");

        if (adapters.Count > 0)
        {
            AnsiConsole.MarkupLine("[bold]Adapters:[/]");

            foreach (var adapter in adapters)
                AnsiConsole.MarkupLine($"  [dim]-[/] {Markup.Escape(adapter)}");
        }

        if (assetFiles.Count > 0)
        {
            AnsiConsole.MarkupLine("[bold]Assets:[/]");
            var projectDir = Path.GetDirectoryName(csproj)!;

            foreach (var assetFile in assetFiles)
            {
                var rel = Path.GetRelativePath(projectDir, assetFile);
                AnsiConsole.MarkupLine($"  [dim]-[/] {Markup.Escape(rel)}");
            }
        }

        return 0;
    }

    private static string? FindCsproj(string directory)
    {
        var files = Directory.GetFiles(directory, "*.csproj")
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length == 0)
            return null;

        if (files.Length == 1)
            return files[0];

        AnsiConsole.MarkupLine(
            "[yellow]Multiple .csproj files found in the current directory; using the first one:[/]");

        foreach (var file in files)
        {
            AnsiConsole.MarkupLine($"  [dim]-[/] {Markup.Escape(Path.GetFileName(file))}");
        }

        return files[0];
    }

    private static string? GetProperty(XDocument doc, string name)
    {
        return doc.Descendants(name).FirstOrDefault()?.Value.Trim();
    }

    private static string? GetGondwanaVersion(XDocument doc)
    {
        var packageVersion = doc.Descendants("PackageReference")
            .FirstOrDefault(e =>
                string.Equals(
                    e.Attribute("Include")?.Value,
                    "Gondwana",
                    StringComparison.OrdinalIgnoreCase))
            ?.Attribute("Version")?.Value;

        if (!string.IsNullOrWhiteSpace(packageVersion))
            return packageVersion;

        var hasProjectReference = doc.Descendants("ProjectReference")
            .Any(e =>
                string.Equals(
                    GetProjectReferenceName(e.Attribute("Include")?.Value),
                    "Gondwana",
                    StringComparison.OrdinalIgnoreCase));

        return hasProjectReference ? "project reference" : null;
    }

    private static List<string> GetGondwanaAdapters(XDocument doc, string csproj)
    {
        var packageAdapters = doc.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name));

        var projectAdapters = doc.Descendants("ProjectReference")
            .Where(e => !GameSolution.IsSharedReference(csproj, ProjectPackages.Name(e)))
            .Select(e => GetProjectReferenceName(e.Attribute("Include")?.Value))
            .Where(name => !string.IsNullOrWhiteSpace(name));

        return packageAdapters
            .Concat(projectAdapters)
            .Where(name => name.StartsWith("Gondwana.", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name)
            .ToList();
    }

    private static List<string> FindAssetFiles(string directory, XDocument project)
    {
        try
        {
            return ProjectHealth.AuthoredFiles(directory, ProjectHealth.ArchiveCopy(project), (_, _) => { })
                .Where(path => path.EndsWith(".gaf", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".assets", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static string? DetectHost(List<string> adapters)
    {
        if (adapters.Any(a => a.Equals("Gondwana.WinForms", StringComparison.OrdinalIgnoreCase) ||
                              a.Equals("Gondwana.WinForms.Hosting", StringComparison.OrdinalIgnoreCase)))
            return "WinForms";

        if (adapters.Any(a => a.StartsWith("Gondwana.Avalonia", StringComparison.OrdinalIgnoreCase)))
            return "Avalonia";

        if (adapters.Any(a => a.Equals("Gondwana.Blazor", StringComparison.OrdinalIgnoreCase)))
            return "Blazor";

        return null;
    }

    private static string GetProjectReferenceName(string? includePath)
    {
        if (string.IsNullOrWhiteSpace(includePath))
            return string.Empty;

        var fileName = includePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return Path.GetFileNameWithoutExtension(fileName ?? includePath);
    }
}
