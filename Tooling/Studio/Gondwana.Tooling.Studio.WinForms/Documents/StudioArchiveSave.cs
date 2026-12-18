using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>Detached bytes and history identity captured together, before waiting for readers.</summary>
internal sealed record ArchiveWrite(
    AssetLocation Target,
    string Source,
    string? Password,
    bool Encrypt,
    long Checkpoint,
    PackedSave? Entry,
    byte[]? Expected,
    IReadOnlyDictionary<AssetsFileEntry, byte[]>? Contents)
{
    internal static ArchiveWrite? Capture(StudioDocument model, AssetLocation target)
    {
        if (target.AssetEntryName is not null)
        {
            var entry = PackedSave.Capture(model);
            return new(target, target.Path, model.ArchivePassword, false, entry.Checkpoint,
                entry, model.OriginalEntry, null);
        }

        if (model.Kind != "asset" || model.Editor is not IArchiveSaveTarget editor)
            return null;

        var archive = editor.AssetsFile;
        return new(target, editor.FilePath, archive.Password, archive.UseEncryption, editor.History.CaptureCheckpoint(),
            null, model.ArchiveHash, AssetImportPlan.Snapshot(archive));
    }

    internal byte[] Install(Action beforeInstall)
    {
        if (Entry is null)
        {
            return StringComparer.OrdinalIgnoreCase.Equals(Source, Target.Path)
                ? AssetArchivePersistence.Commit(Contents!, Target.Path, Expected, Password, Encrypt, beforeInstall)
                : AssetArchiveCopy.SaveVersioned(Source, Contents!, Target.Path, Password, Encrypt, beforeInstall);
        }

        // Start from the current container. Unrelated entries may have changed since this editor opened.
        using var current = StudioArchiveSnapshot.Open(Target.Path, Password);

        if (!StudioArchiveSnapshot.Entry(current.Archive, Target).AsSpan().SequenceEqual(Expected))
            throw new IOException(
                $"The entry changed since it was opened: {Target}. Reload document, or Save As to retain your edits separately.");

        using var bytes = new MemoryStream(Entry.Bytes, writable: false);
        current.Archive.Add(Target.AssetType, Target.AssetEntryName!, bytes);
        return AssetArchivePersistence.Commit(current.Archive, Target.Path, current.Hash, beforeInstall);
    }
}

/// <summary>
/// A tab retains at most one receipt for its own location and one for an unadopted copy.
/// A retry must verify the installed bytes before accepting the checkpoint.
/// </summary>
internal sealed class StudioArchiveSave(StudioDocument model)
{
    private sealed record Receipt(AssetLocation Target, byte[] Hash, long Checkpoint, PackedSave? Entry);

    // An unadopted Save As must neither dirty the source nor displace a failed save of that source.
    private Receipt? _installed;
    private Receipt? _copy;
    internal bool NeedsVerification => _installed is not null;
    internal Func<string, string?, StudioArchiveSnapshot> Reopen { get; set; } = StudioArchiveSnapshot.Open;

    internal void ClearReceipts()
    {
        _installed = null;
        _copy = null;
    }

    // Call under the archive reader gate on a worker. Only the dispatched blocks touch live editors.
    internal StudioSaveResult Save(StudioSaveRequest request, Func<StudioDocument[]> documents, Action<Action> onUi,
        Action? beforeInstall = null)
    {
        var write = request.Archive!;
        var receipt = DocumentLocationComparer.Instance.Equals(_installed?.Target, write.Target)
            ? _installed
            : _copy;

        if (receipt is null || !DocumentLocationComparer.Instance.Equals(receipt.Target, write.Target))
        {
            onUi(CheckReady);
            var hash = write.Install(() => onUi(() =>
            {
                beforeInstall?.Invoke();
                CheckReady();
            }));

            receipt = new(write.Target, hash, write.Checkpoint, write.Entry);
        }

        try
        {
            // Hash only open entries and watched dependencies. Capture addresses on the UI thread,
            // then re-evaluate the live set at adoption in case a tab appeared during the read.
            AssetLocation[] observed = [];
            onUi(() => observed = documents().SelectMany(item => item.Subscriptions.Dependencies.Keys
                    .Append(item.PackedLocation()))
                .OfType<AssetLocation>()
                .Where(location => StringComparer.OrdinalIgnoreCase.Equals(location.Path, request.Destination))
                .ToArray());

            // Deny replacement between verification and adoption. No file handle survives this operation.
            using var guard = File.OpenRead(write.Target.Path);
            using var snapshot = Reopen(write.Target.Path, write.Password);

            if (!snapshot.Hash.AsSpan().SequenceEqual(receipt.Hash))
                throw new IOException("The archive changed again after installation. Reload or choose another Save As destination.");

            // Empty ZIPs have no entries from which to infer the requested encryption policy.
            if (write.Encrypt && !snapshot.Archive.GetAllEntries().Any())
                snapshot.PreserveEncryption(write.Target.Path, write.Password);

            foreach (var location in observed)
                snapshot.ContentHash(location);

            StudioSaveResult? result = null;
            onUi(() =>
            {
                request.Plan.CheckOwner(request.Destination);
                var affected = StudioSaveResult.Affected(model, request.Destination, documents());
                var notificationError = Reconcile(receipt, snapshot, affected);
                request.Adopt(write.Target);

                if (notificationError is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(notificationError);

                ClearReceipts();
                result = new(affected, receipt.Checkpoint != write.Checkpoint);
            });

            return result!;
        }
        catch (Exception error)
        {
            // The history checkpoint still describes the last accepted bytes. Undoing to it cannot
            // make this document clean while different installed bytes are waiting for verification.
            onUi(() =>
            {
                if (DocumentLocationComparer.Instance.Equals(model.Location, receipt.Target))
                    _installed = receipt;
                else
                    _copy = receipt;
            });

            throw new InvalidOperationException(
                $"The archive was written to '{request.Destination}', but Studio could not verify or adopt it. " +
                $"Retry Save to verify the installed copy, or Save As to a different file. {error.Message}", error);
        }

        void CheckReady()
        {
            request.Plan.CheckOwner(request.Destination);

            if (write.Entry is null)
            {
                if (model.History!.CaptureCheckpoint() != write.Checkpoint)
                    throw new InvalidOperationException("The archive changed while saving. Retry the save.");
            }
            else if (documents().Any(item => item.Kind == "asset" &&
                         StringComparer.OrdinalIgnoreCase.Equals(item.Path(), request.Destination) && item.Dirty()))
                throw new InvalidOperationException(
                    "The GAF editor has unsaved changes. Save it first, then retry this packed save. Conflicting entry changes will require Reload document or Save As.");
        }
    }

    private Exception? Reconcile(Receipt receipt, StudioArchiveSnapshot saved, StudioDocument[] affected)
    {
        Exception? notificationError = null;
        var destination = receipt.Target.Path;
        var password = saved.Archive.Password;
        var parent = affected.FirstOrDefault(item => item.Kind == "asset" &&
            (item == model || StringComparer.OrdinalIgnoreCase.Equals(item.Path(), destination)));

        if (parent is not null && parent != model && parent.Dirty())
            throw new InvalidOperationException("The GAF editor has new unsaved changes. Preserve those edits before retrying.");

        // Finish comparing entries before ownership can transfer to a GAF editor.
        var stale = new HashSet<StudioDocument>();
        var siblings = new Dictionary<StudioDocument, bool>();

        foreach (var item in affected)
        {
            if (item != model && item.PackedLocation() is { } entry &&
                StringComparer.OrdinalIgnoreCase.Equals(entry.Path, destination))
                siblings.Add(item, saved.ContentHash(entry) is { } hash && hash == item.AcceptedSource?.ContentHash);

            foreach (var (location, accepted) in item.Subscriptions.Dependencies)
            {
                if (StringComparer.OrdinalIgnoreCase.Equals(location.Path, destination) &&
                    (saved.ContentHash(location) is not { } current || current != accepted.ContentHash))
                    stale.Add(item);
            }
        }

        if (parent is not null)
        {
            var editor = (IArchiveSaveTarget)parent.Editor;

            if (parent == model && StringComparer.OrdinalIgnoreCase.Equals(editor.FilePath, destination))
            {
                // The live buffer already owns all entries and may include a later edit.
                if (editor.History.CaptureCheckpoint() == receipt.Checkpoint)
                    editor.AcceptSavedArchive(editor.AssetsFile, receipt.Hash);
                else
                {
                    editor.AcceptedHash = receipt.Hash;
                    editor.History.AcceptCheckpoint(receipt.Checkpoint);
                }
            }
            else
            {
                if (parent == model && editor.History.CaptureCheckpoint() != receipt.Checkpoint)
                    throw new InvalidOperationException("A newer edit prevents adopting this copy. Choose a new Save As destination.");

                try
                {
                    editor.AcceptSavedArchive(saved.Archive, receipt.Hash, externalRefresh: parent != model);
                }
                catch (Exception error)
                {
                    // Inspect ownership after the editor's finally block has run.
                    if (!ReferenceEquals(editor.AssetsFile, saved.Archive))
                        throw;

                    // A notification failed after the editor took ownership. Finish binding
                    // the verified file and its path, but keep the receipt for a safe retry.
                    notificationError = error;
                }

                saved.Detach();
            }

            Adopt(parent);
        }

        foreach (var (sibling, unchanged) in siblings)
        {
            if (unchanged)
                Adopt(sibling);
            else
                sibling.Conflict.InvalidateEntry();
        }

        foreach (var item in stale)
            item.PreviewStale = true;

        if (receipt.Entry is { } packed)
        {
            Adopt(model);
            packed.Accept(model);
        }

        return notificationError;

        void Adopt(StudioDocument item)
        {
            if (item != parent)
                item.ArchiveHash = receipt.Hash;

            item.ArchivePassword = password;
            item.Conflict.Clear();
        }
    }
}
