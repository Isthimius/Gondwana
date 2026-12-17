using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>One entry and the history state represented by its bytes, captured before draining readers.</summary>
internal sealed record PackedSave(byte[] Bytes, long Checkpoint)
{
    internal static PackedSave Capture(StudioDocument model)
    {
        long checkpoint = model.History!.CaptureCheckpoint();
        return new(model.SerializePacked!(), checkpoint);
    }

    internal void Accept(StudioDocument model)
    {
        var history = model.History!;
        model.OriginalEntry = Bytes;

        if (!history.InTransaction && history.CaptureCheckpoint() == Checkpoint)
            model.AcceptPackedSave!();
        else
            history.AcceptCheckpoint(Checkpoint);
    }
}

internal sealed record StudioSaveRequest(AssetLocation Target, DefinitionSave Plan, ArchiveWrite? Archive,
    Action<AssetLocation> Adopt)
{
    internal string Destination => Target.Path;

    internal StudioSaveResult WriteLoose(StudioDocument model, Func<StudioDocument[]> documents)
    {
        Plan.Write(model.Save, () =>
        {
            model.ArchiveHash = null;
            model.OriginalEntry = null;
            model.ArchivePassword = null;
            model.Conflict.Clear();
            Adopt(Target);
            model.ArchiveSave.ClearReceipts();
        });

        return new(StudioSaveResult.Affected(model, Destination, documents()));
    }
}

internal sealed record StudioSaveResult(StudioDocument[] Refresh, bool RecoveredOlderCheckpoint = false)
{
    // Include known dependencies even if their parent directory could not be watched.
    internal static StudioDocument[] Affected(StudioDocument owner, string destination, StudioDocument[] documents) =>
        documents.Where(item => item == owner ||
            StringComparer.OrdinalIgnoreCase.Equals(item.Location?.Path, destination) ||
            item.Subscriptions.Dependencies.Keys.Any(key => StringComparer.OrdinalIgnoreCase.Equals(key.Path, destination))).ToArray();

    internal void VerifyCompletion()
    {
        if (RecoveredOlderCheckpoint)
            throw new InvalidOperationException("The previous save was verified. Newer edits are still pending. Save again to write them.");
    }
}

/// <summary>One operation per tab, including reentrant saves while a modal prompt is open.</summary>
internal sealed class StudioSaveCoordinator(StudioDocument model)
{
    internal StudioArchiveSave Archives { get; } = model.ArchiveSave;
    internal Task<bool>? Pending { get; private set; }
    internal bool Busy => Pending is { IsCompleted: false };

    // Save whole containers first. Children then compare their original entry with the new container.
    internal static StudioDockDocument[] Batch(IEnumerable<StudioDockDocument> tabs) =>
        tabs.OrderBy(item => item.Document.Kind == "asset" ? 0 : 1).ToArray();

    internal Task<StudioSaveResult> PersistAsync(StudioSaveRequest request, DirectoryPanel browser,
        Func<StudioDocument[]> documents, Func<Action, Task> onUi, Action? beforeInstall)
    {
        if (request.Archive is null)
            return Task.FromResult(request.WriteLoose(model, documents));

        // Only a worker waits for dispatch. No scan or archive I/O runs on the UI thread.
        return browser.RunWithoutArchiveReadsAsync(
            () => Task.Run(() => Archives.Save(request, documents,
                action => onUi(action).GetAwaiter().GetResult(), beforeInstall)), CancellationToken.None);
    }

    internal Task<bool> Run(Func<Task<bool>> operation)
    {
        if (Pending is { IsCompleted: false } pending)
            return pending;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Pending = completion.Task;
        _ = CompleteAsync();
        return completion.Task;

        async Task CompleteAsync()
        {
            try
            {
                completion.SetResult(await operation());
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }
    }

    internal StudioSaveRequest? Prepare(bool saveAs, string? destination, bool onlyIfDirty,
        Func<StudioDocument, string?> choosePath, Func<IReadOnlyList<string>, bool> allowInvalid,
        Action<AssetLocation> checkOwner, Action<AssetLocation> adopt, Action<Exception, string?> commitFailure,
        out bool alreadySaved)
    {
        var input = model.CommitForSave?.Invoke(model.Caption) ?? (model.CommitEdits(), null, null);

        if (!DefinitionSave.Commit(input, commitFailure, onlyIfDirty ? model.Dirty : null, out alreadySaved) ||
            !model.CanSave())
            return null;

        var packed = !saveAs && destination is null ? model.PackedLocation() : null;
        destination ??= packed?.Path ?? (saveAs || model.Path() is null ? choosePath(model) : model.Path());

        AssetLocation Target(string path) => packed ?? new AssetLocation(StudioDocument.TypeFor(model.Extension), path);

        var plan = DefinitionSave.Prepare(destination, path => packed is not null || model.AcceptsDestination(path),
            path => checkOwner(Target(path)), model.Validate, allowInvalid);

        if (plan is null)
            return null;

        // A validation dialog may have pumped a close or a competing open before capture.
        plan.CheckOwner(plan.Destination);
        var target = Target(plan.Destination);
        return new(target, plan, ArchiveWrite.Capture(model, target), adopt);
    }
}
