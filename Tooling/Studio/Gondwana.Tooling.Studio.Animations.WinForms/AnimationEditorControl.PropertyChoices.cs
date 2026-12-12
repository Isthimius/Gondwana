namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private AnimationNextCyclePreviewCache? _nextCyclePreviewCache;

    private void RefreshNextCycleProperties()
    {
        if (IsDisposed || Disposing)
        {
            ClearNextCycleProperties();
            return;
        }

        var previous = _propertyAdapter.Visuals;
        _propertyAdapter.Visuals = null;
        previous?.Dispose();
        _nextCyclePreviewCache ??= new AnimationNextCyclePreviewCache(_packages);

        RefreshAnimationSources();
        var selected = Definition;
        var source = new AnimationNextCyclePropertySource(Document, _nextCyclePreviewCache, _sources.ToArray(),
            () => !IsDisposed && !Disposing && ReferenceEquals(Definition, selected) &&
                  ReferenceEquals(_properties.SelectedObject, _propertyAdapter) &&
                  !Document.History.InTransaction && !Document.History.IsExecuting, _animationSources);

        _propertyAdapter.Visuals = source;
        source.PreparePreview(_propertyAdapter.NextCycleKey);
    }

    private void ClearNextCycleProperties()
    {
        var previous = _propertyAdapter.Visuals;
        _propertyAdapter.Visuals = null;
        previous?.Dispose();
        _nextCyclePreviewCache?.Dispose();
        _nextCyclePreviewCache = null;
    }
}
