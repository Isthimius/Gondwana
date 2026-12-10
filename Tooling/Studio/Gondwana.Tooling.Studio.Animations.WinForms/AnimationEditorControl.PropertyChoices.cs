namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private void RefreshNextCycleProperties()
    {
        ClearNextCycleProperties();

        if (IsDisposed || Disposing)
            return;

        var selected = Definition;
        var source = new AnimationNextCyclePropertySource(Document, _packages, _sources.ToArray(),
            () => !IsDisposed && !Disposing && ReferenceEquals(Definition, selected) &&
                  ReferenceEquals(_properties.SelectedObject, _propertyAdapter) &&
                  !Document.History.InTransaction && !Document.History.IsExecuting);

        _propertyAdapter.Visuals = source;
        source.PreparePreview(_propertyAdapter.NextCycleKey);
    }

    private void ClearNextCycleProperties()
    {
        var previous = _propertyAdapter.Visuals;
        _propertyAdapter.Visuals = null;
        previous?.Dispose();
    }
}
