using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Gondwana.Cli.Commands;

// Recognize only the optional import in generated host projects. Never evaluate an import or
// resolve a user-supplied MSBuild expression to decide whether a package edit is safe.
internal static class TemplatePackImport
{
    private const string RelativePath = "../Shared/AssetPacks.targets";
    // Earlier games shipped the staging target without the optional validation step.
    private const string StagingOnlySha256 = "07C1B9D6588641571B38673216DE5F2AE31ADCDF7B7862BE51FAA2122C907544";
    private static readonly Lazy<string> Template = new(ReadTemplate);

    internal static bool Matches(XElement import, XDocument project, string projectPath) =>
        import.Parent == project.Root && import.Name == "Import" && !import.Nodes().Any() &&
        import.Attributes().Count() == 2 && (string?)import.Attribute("Project") == RelativePath &&
        (string?)import.Attribute("Condition") == $"Exists('{RelativePath}')" &&
        project.Descendants("ProjectReference").Any(reference =>
            GameSolution.IsSharedReference(projectPath, (string?)reference.Attribute("Include") ?? ""));

    internal static bool HasTrustedTargets(string projectPath)
    {
        var target = Path.GetFullPath(RelativePath, Path.GetDirectoryName(projectPath)!);

        try
        {
            if (File.GetAttributes(Path.GetDirectoryName(target)!).HasFlag(FileAttributes.ReparsePoint))
                return false;

            var attributes = File.GetAttributes(target);

            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return false;

            // Bound the read to the shipped template plus room for CRLF and an encoding preamble.
            if (new FileInfo(target).Length > 2 * Template.Value.Length + 4)
                return false;

            var contents = Normalize(File.ReadAllText(target));
            return contents == Template.Value ||
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contents))) == StagingOnlySha256;
        }
        catch (FileNotFoundException)
        {
            // Hosts added to older games have the exact Exists guard but no staging file.
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ReadTemplate()
    {
        using var source = typeof(TemplatePackImport).Assembly.GetManifestResourceStream("Gondwana.Cli.AssetPacks.targets")
            ?? throw new InvalidOperationException("The CLI is missing its asset pack template.");
        using var reader = new StreamReader(source);
        return Normalize(reader.ReadToEnd());
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
