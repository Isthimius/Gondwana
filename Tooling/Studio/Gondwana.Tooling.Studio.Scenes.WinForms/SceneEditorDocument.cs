using System.ComponentModel;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed class SceneEditorDocument : DockContent, IStandaloneDocument
{
    string? IStandaloneDocument.SessionPath => Document.FilePath;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EditorSourceMonitorController.Document? Sources { get; set; }

    public DocumentClose CloseReview { get; }

    /// <summary>Gets the mutable document hosted in this dock tab.</summary>
    public SceneDocument Document { get; }

    /// <summary>Gets the editor control owned and disposed by this dock tab.</summary>
    public SceneEditorControl Editor { get; }

    /// <summary>Gets or sets whether closing bypasses the pending-edit and unsaved-change checks.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CloseApproved { get; set; }

    /// <summary>Creates a dock tab hosting the supplied document and tracking its dirty state in the caption.</summary>
    /// <param name="document">The mutable authoring document to edit.</param>
    /// <param name="save">Callback receiving this tab and a Save As flag; close confirmation passes false and closes only when saving succeeds.</param>
    public SceneEditorDocument(
        SceneDocument document,
        Func<SceneEditorDocument, bool, bool> save)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        ArgumentNullException.ThrowIfNull(save);
        Editor = new SceneEditorControl(document);
        Editor.SaveRequested = () => save(this, false);

        CloseReview = StandaloneCommands.Review(this, Document, Editor, "Unsaved scene definition", save);
        DockAreas = DockAreas.Document | DockAreas.Float;
        Controls.Add(Editor);

        Document.Changed += DocumentChanged;

        FormClosing += (_, e) =>
        {
            if (!e.Cancel && !CloseApproved)
                e.Cancel = !ConfirmClose();
        };

        ToolingAppearance.Apply(this);
        UpdateCaption();
    }

    /// <summary>
    /// Commits pending editor input to the document.
    /// </summary>
    /// <returns><see langword="true"/> if the pending edits were committed; otherwise, <see langword="false"/>.</returns>
    public bool CommitEdits() => Editor.CommitEdits();

    /// <summary>
    /// Validates the current document and refreshes the displayed diagnostics.
    /// </summary>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public IReadOnlyList<string> UpdateValidation() =>
        Editor.UpdateValidation();

    /// <summary>
    /// Adds tilesheet definition files to the document's source list.
    /// </summary>
    /// <param name="paths">The paths of the source files to add.</param>
    public void AddTilesheetSources(IEnumerable<string> paths) =>
        Editor.AddTilesheetSources(paths);

    /// <summary>
    /// Adds animation definition files to the document's source list.
    /// </summary>
    /// <param name="paths">The paths of the source files to add.</param>
    public void AddAnimationSources(IEnumerable<string> paths) =>
        Editor.AddAnimationSources(paths);

    /// <summary>
    /// Shows the named editor pane.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the named pane was found; otherwise, <see langword="false"/>.</returns>
    public bool ShowPane(string paneName) =>
        Editor.ShowPane(paneName);

    /// <summary>
    /// Determines whether the named editor pane is visible.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the pane is visible; otherwise, <see langword="false"/>.</returns>
    public bool IsPaneVisible(string paneName) =>
        Editor.IsPaneVisible(paneName);

    /// <summary>
    /// Shows every editor pane.
    /// </summary>
    public void ShowAllPanes() =>
        Editor.ShowAllPanes();

    /// <summary>
    /// Prompts to save pending changes before closing the document.
    /// </summary>
    /// <returns><see langword="true"/> if the document may be closed; otherwise, <see langword="false"/>.</returns>
    public bool ConfirmClose()
    {
        return CloseReview.Approve();
    }

    private void DocumentChanged(object? sender, EventArgs e) =>
        UpdateCaption();

    private void UpdateCaption()
    {
        Text = (Document.FilePath is null
                   ? "Untitled.gscn"
                   : Path.GetFileName(Document.FilePath)) +
               (Document.IsDirty ? " *" : string.Empty);

        ToolTipText =
            Document.FilePath ??
            "Unsaved GSCN definition";
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Document.Changed -= DocumentChanged;

        base.Dispose(disposing);

        if (disposing)
            Document.Dispose();
    }
}
