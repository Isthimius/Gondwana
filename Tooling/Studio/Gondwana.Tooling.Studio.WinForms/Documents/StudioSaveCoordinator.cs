using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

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

internal sealed record StudioSaveRequest(AssetLocation Target, DefinitionSave Plan, PackedSave? Entry)
{
    internal string Destination => Target.Path;

    internal void WriteLoose(StudioDocument model)
    {
        Plan.Write(model.Save, () =>
        {
            model.ArchiveHash = null;
            model.OriginalEntry = null;
            model.ArchivePassword = null;
        });
    }
}

/// <summary>One operation per tab, including reentrant saves while a modal prompt is open.</summary>
internal sealed class StudioSaveCoordinator(StudioDocument model)
{
    internal Task<bool>? Pending { get; private set; }
    internal bool Busy => Pending is { IsCompleted: false };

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
        Action<AssetLocation> checkOwner, Action<Exception, string?> commitFailure, out bool alreadySaved)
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

        return plan is null ? null : new(Target(plan.Destination), plan, packed is null ? null : PackedSave.Capture(model));
    }
}
