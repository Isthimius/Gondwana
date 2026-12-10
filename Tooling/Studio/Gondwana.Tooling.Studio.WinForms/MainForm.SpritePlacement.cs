using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private sealed class StudioSpriteOwner(MainForm studio, StudioDockDocument tab, SpriteEditorControl editor)
        : ISceneSpriteOwner
    {
        public AssetLocation? Location => editor.Document.Location;
        public object Session => editor.Document;
        public long Revision => editor.Document.Revision;
        public IReadOnlyList<SpriteDefinition> Definitions => editor.Document.Definitions;

        public bool CanPlace => !tab.IsDisposed && tab.Enabled && !editor.IsDisposed && !tab.Document.ContentStale &&
                                !editor.Document.History.InTransaction && !editor.Document.History.IsExecuting &&
                                (!studio._saves.TryGetValue(tab, out var save) || save.IsCompleted);

    }

    private IReadOnlyList<ISceneSpriteOwner> GetSpriteOwners() => _documents
        .Where(tab => !tab.IsDisposed && tab.Document.Editor is SpriteEditorControl { IsDisposed: false })
        .Select(tab => (ISceneSpriteOwner)new StudioSpriteOwner(this, tab, (SpriteEditorControl)tab.Document.Editor))
        .ToArray();

    private IEnumerable<SceneEditorControl> SceneEditors() => _documents
        .Where(tab => !tab.IsDisposed).Select(tab => tab.Document.Editor).OfType<SceneEditorControl>();

    private void SpriteDocumentChanged(object? sender, EventArgs e)
    {
        foreach (var scene in SceneEditors())
            scene.InvalidateSpriteOwners();
    }

    private void SpriteRegistryChanged()
    {
        foreach (var scene in SceneEditors())
            scene.InvalidateSpriteOwners(reloadSaved: true);
    }

    private void OpenSceneSource(Gondwana.Tooling.Assets.ResourceAddress address)
    {
        var result = Navigate(address);
        _output.Log(result.Message);
        _statusBar.Report(result.Message);
    }

    private void CancelInactiveSpritePlacements()
    {
        foreach (var scene in SceneEditors())
            if (!ReferenceEquals(scene, ActiveDocument?.Document.Editor))
                scene.CancelSpritePlacement();
    }

    private bool CommitActiveHistoryEdits() => ActiveDocument?.Document.CommitEdits() == true;
}
