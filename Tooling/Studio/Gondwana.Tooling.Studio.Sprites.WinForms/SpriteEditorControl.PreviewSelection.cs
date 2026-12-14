using Gondwana.Drawing.Sprites.GSPR;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private enum TemplatePreviewKind { Startup, Frame, Animation }

    private readonly record struct TemplatePreviewAssignment(
        SpriteFrameDefinition? Frame,
        string? AnimationKey,
        string? MachineKey,
        string? InitialState,
        bool StartAnimation);

    private readonly Dictionary<TemplatePreviewAssignment, TemplatePreviewKind> _templatePreviewChoices = [];
    private readonly Queue<TemplatePreviewAssignment> _templatePreviewChoiceOrder = new();
    private SpriteDefinition? _templatePreviewDefinition;
    private TemplatePreviewAssignment _templatePreviewAssignment;
    private TemplatePreviewKind _templatePreviewKind;

    private void ObservePreviewAssignments()
    {
        var entry = SelectedTemplate;
        var assignment = new TemplatePreviewAssignment(
            entry.Frame is { } frame ? frame with { } : null,
            entry.AnimationKey,
            entry.AnimationStateMachineKey,
            entry.CurrentState,
            entry.StartAnimation);

        if (!ReferenceEquals(_templatePreviewDefinition, entry))
        {
            ClearPreviewAssignments();
            _templatePreviewDefinition = entry;
            _templatePreviewAssignment = assignment;
            RememberPreviewAssignment();
            return;
        }

        if (assignment == _templatePreviewAssignment)
            return;

        if (_templatePreviewChoices.TryGetValue(assignment, out var previousChoice))
            _templatePreviewKind = previousChoice;
        else if (assignment.StartAnimation != _templatePreviewAssignment.StartAnimation || assignment.MachineKey != _templatePreviewAssignment.MachineKey ||
                 assignment.InitialState != _templatePreviewAssignment.InitialState)
            _templatePreviewKind = TemplatePreviewKind.Startup;
        else if (assignment.Frame != _templatePreviewAssignment.Frame)
            _templatePreviewKind = TemplatePreviewKind.Frame;
        else
            _templatePreviewKind = TemplatePreviewKind.Animation;

        _templatePreviewAssignment = assignment;
        RememberPreviewAssignment();
    }

    private void RememberPreviewAssignment()
    {
        if (!_templatePreviewChoices.ContainsKey(_templatePreviewAssignment))
            _templatePreviewChoiceOrder.Enqueue(_templatePreviewAssignment);

        _templatePreviewChoices[_templatePreviewAssignment] = _templatePreviewKind;

        // Retain enough local view choices for the current undo window and its baseline.
        // These snapshots never retain source bitmaps or add document history entries.
        int limit = Math.Min(Document.History.Limit, 200) + 1;

        while (_templatePreviewChoiceOrder.Count > limit)
            _templatePreviewChoices.Remove(_templatePreviewChoiceOrder.Dequeue());
    }

    private void ClearPreviewAssignments()
    {
        _templatePreviewChoices.Clear();
        _templatePreviewChoiceOrder.Clear();
        _templatePreviewDefinition = null;
        _templatePreviewAssignment = default;
        _templatePreviewKind = TemplatePreviewKind.Startup;
    }

    private bool PreviewUsesAnimation(SpriteDefinition entry) =>
        _templatePreviewKind == TemplatePreviewKind.Animation ||
        _templatePreviewKind == TemplatePreviewKind.Startup && entry.StartAnimation;

    private void PreviewFrameAssignment(SpriteDefinition definition) =>
        PreviewAssignment(definition, TemplatePreviewKind.Frame);

    private void PreviewAnimationAssignment(SpriteDefinition definition) =>
        PreviewAssignment(definition, TemplatePreviewKind.Animation);

    private void PreviewAssignment(SpriteDefinition definition, TemplatePreviewKind kind)
    {
        if (IsDisposed || Disposing || !ReferenceEquals(SelectedTemplate, definition))
            return;

        ObservePreviewAssignments();
        _templatePreviewKind = kind;
        RememberPreviewAssignment();
        RefreshDocumentState();
    }
}
