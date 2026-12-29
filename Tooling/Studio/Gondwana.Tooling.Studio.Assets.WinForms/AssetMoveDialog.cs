using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Shared scope, destination, credential, and preview workflow for Studio and standalone moves.</summary>
public static class AssetMoveDialog
{
    /// <summary>Reviews a move and invokes the host's guarded executor only after confirmation.</summary>
    /// <param name="owner">Dialog owner.</param>
    /// <param name="source">Exact original location; for whole archives only its path is used.</param>
    /// <param name="scope">Suggested explicit directory or GAF scope.</param>
    /// <param name="execute">Host executor, responsible for open-document protection and refresh.</param>
    /// <param name="wholeArchive">Whether to move every entry and retire the entire GAF.</param>
    /// <param name="knownPasswords">Known credentials indexed by absolute archive path.</param>
    /// <returns>Whether the transaction completed.</returns>
    public static bool Show(
        IWin32Window owner,
        AssetLocation source,
        string scope,
        Action<AssetRelocationPlan> execute,
        bool wholeArchive = false,
        IReadOnlyDictionary<string, string?>? knownPasswords = null)
    {
        var destination = InputDialog.Show(
            owner,
            "Move / Rename",
            "Destination file or GAF path:",
            source.Path);

        if (string.IsNullOrWhiteSpace(destination))
            return false;

        string? entry = null;

        if (!wholeArchive)
        {
            entry = InputDialog.Show(
                owner,
                "Destination storage",
                "Typed GAF entry name; leave empty for a loose destination:",
                source.AssetEntryName ?? "");

            if (entry is null)
                return false;

            if (entry.Length == 0)
                entry = null;
        }

        return ReviewMove(owner, source, destination, entry, scope, execute, wholeArchive, knownPasswords);
    }

    /// <summary>Renames a physical file in place using the same reviewed, reference-aware relocation workflow.</summary>
    /// <param name="owner">Dialog owner.</param>
    /// <param name="path">Existing loose file or archive path.</param>
    /// <param name="scope">Suggested explicit directory or archive search scope.</param>
    /// <param name="execute">Host executor responsible for open-document protection and refresh.</param>
    /// <param name="knownPasswords">Known archive credentials.</param>
    /// <returns>Whether the transaction completed.</returns>
    public static bool ShowRenameFile(
        IWin32Window owner,
        string path,
        string scope,
        Action<AssetRelocationPlan> execute,
        IReadOnlyDictionary<string, string?>? knownPasswords = null) =>
        ShowRename(
            owner,
            new AssetLocation(AssetImportPlan.InferType(path), Path.GetFullPath(path)),
            scope,
            execute,
            knownPasswords);

    internal static bool ShowRename(
        IWin32Window owner,
        AssetLocation source,
        string scope,
        Action<AssetRelocationPlan> execute,
        IReadOnlyDictionary<string, string?>? knownPasswords)
    {
        var packed = source.AssetEntryName is not null;
        var current = source.AssetEntryName ?? source.Path;
        string? name = InputDialog.Show(
            owner,
            packed ? "Rename entry" : "Rename file (save and close documents first)",
            "New filename (keep the extension):",
            Path.GetFileName(current));

        if (string.IsNullOrWhiteSpace(name))
            return false;

        string destination;

        try
        {
            destination = RenameDestination(current, name, packed);
        }
        catch (ArgumentException ex)
        {
            ThemedMessageBox.Show(owner, ex.Message, "Rename not completed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        return ReviewMove(
            owner,
            source,
            packed ? source.Path : destination,
            packed ? destination : null,
            scope,
            execute,
            !packed && AssetArchiveFormat.IsArchive(source.Path),
            knownPasswords,
            renameFile: true);
    }

    internal static string RenameDestination(string sourcePath, string name, bool packed = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(sourcePath), Path.GetExtension(name), StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith('.') || name.EndsWith(' '))
            throw new ArgumentException("Enter a filename in the same directory with the original file extension.", nameof(name));

        var originalName = Path.GetFileName(sourcePath);

        if (string.Equals(originalName, name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a different filename. Case-only renames are not supported.", nameof(name));

        // An entry prefix is part of the archive key. Keep its exact separators and spelling.
        return packed
            ? sourcePath[..^originalName.Length] + name
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sourcePath))!, name);
    }

    private static bool ReviewMove(
        IWin32Window owner,
        AssetLocation source,
        string destination,
        string? entry,
        string scope,
        Action<AssetRelocationPlan> execute,
        bool wholeArchive,
        IReadOnlyDictionary<string, string?>? knownPasswords,
        bool renameFile = false)
    {
        var selectedScope = InputDialog.Show(
            owner,
            "Search scope",
            "Directory to inspect recursively, or one GAF/ZIP. References outside the inspected scope and game code are UNKNOWN:",
            scope);

        if (string.IsNullOrWhiteSpace(selectedScope))
            return false;

        var credential = AssetOperationDialog.Credentials(owner, knownPasswords);

        try
        {
            var plan = wholeArchive
                ? AssetRelocationPlan.MoveArchive(
                    source.Path,
                    destination,
                    selectedScope,
                    credential)
                : AssetRelocationPlan.Create(
                    selectedScope,
                    [new(source, new(source.AssetType, Path.GetFullPath(destination), entry))],
                    credential);

            var preview = source.AssetEntryName is null
                ? plan.Preview
                : plan.Preview.Prepend("Confirming clears this archive's Undo history. This change cannot be undone.");

            if (!AssetOperationDialog.Review(
                    owner,
                    renameFile ? "Rename preview — changes will be saved to disk" : "Move preview — changes will be saved to disk",
                    preview,
                    renameFile ? "Rename" : "Move"))
                return false;

            execute(plan);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            ThemedMessageBox.Show(
                owner,
                ex.Message,
                renameFile ? "Rename not completed" : "Move not completed",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            return false;
        }
    }
}
