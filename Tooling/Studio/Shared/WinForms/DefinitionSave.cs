using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Rules shared by definition hosts. Dialogs, archive locking and tab ownership stay with the host.</summary>
internal sealed record DefinitionSave(string Destination, bool AllowInvalid, Action<string> CheckOwner,
    DocumentSourceVersion? ExpectedDestination)
{
    internal static bool IsDirty<T>(IDefinitionDocument<T> model, IDefinitionEditor<T> editor) where T : class =>
        model.IsDirty || editor.HasPendingEdits;

    internal static bool Commit(
        (bool Committed, Exception? Error, string? Pane) result,
        Action<Exception, string?> report,
        Func<bool>? onlyIfDirty,
        out bool alreadySaved)
    {
        alreadySaved = false;

        if (!result.Committed)
        {
            if (result.Error is not null)
                report(result.Error, result.Pane);

            return false;
        }

        // A focused field may be the only change. Never sample dirty state before committing it.
        alreadySaved = onlyIfDirty is not null && !onlyIfDirty();
        return !alreadySaved;
    }

    internal static bool HasExtension(string path, string extension) =>
        string.Equals(Path.GetExtension(path), "." + extension, StringComparison.OrdinalIgnoreCase);

    internal static DefinitionSave? Prepare(string? path, Func<string, bool> acceptsDestination,
        Action<string> checkOwner, Func<IReadOnlyList<string>> validate, Func<IReadOnlyList<string>, bool> allowInvalid,
        string? currentPath, bool archive = false)
    {
        if (path is null)
            return null;

        string destination = Path.GetFullPath(path);

        if (!acceptsDestination(destination))
            throw new InvalidOperationException("Choose a filename with the document's format extension.");

        // Preserve the chosen overwrite decision (including absence) across modal validation.
        // Same-path saves use the document's accepted source. Archives use their own receipt protocol.
        var expected = archive || string.Equals(currentPath, destination, StringComparison.OrdinalIgnoreCase)
            ? null
            : DocumentSourceVersion.Read(new(AssetTypes.Misc, destination));

        checkOwner(destination);
        var errors = validate();

        if (errors.Count > 0 && !allowInvalid(errors))
            return null;

        return new(destination, errors.Count > 0, checkOwner, expected);
    }

    internal void Write(Action<string, bool, DocumentSourceVersion?> save, Action accept)
    {
        // Validation prompts can pump messages and open a second tab for this path.
        CheckOwner(Destination);

        // Native models guard installation with DocumentSourceSave and retain the installed version.
        // Never refresh the accepted version from disk, or acknowledge a failed serializer.
        save(Destination, AllowInvalid, ExpectedDestination);
        accept();
    }

    internal static DocumentSourceChange? Conflict(Exception error, AssetLocation? location,
        DocumentSourceVersion? accepted, string? password)
    {
        if (error is not IOException || location is null || accepted is null)
            return null;

        if (error is DocumentSourceConflictException conflict &&
            !DocumentSourceDependencies.Comparer.Equals(conflict.Location, location))
            return null;

        var current = DocumentSourceVersion.Read(location, password);

        if (current == accepted)
            return null;

        var kind = current.Status switch
        {
            DocumentSourceStatus.Missing => DocumentSourceChangeKind.Deleted,
            DocumentSourceStatus.Inaccessible => DocumentSourceChangeKind.Inaccessible,
            _ => DocumentSourceChangeKind.ContentChanged
        };

        return new(location, DocumentSourceRole.Primary, kind, accepted, current);
    }
}
