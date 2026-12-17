using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

/// <summary>Studio-wide commands only; individual editors retain their specialized toolbars.</summary>
public sealed partial class MainForm
{
    private ToolStripMenuItem _saveAllMenuItem = null!;
    private ToolStripDropDownButton _newToolbarButton = null!;
    private ToolStripButton _saveButton = null!;
    private ToolStripButton _saveAsButton = null!;
    private ToolStripButton _saveAllButton = null!;
    private ToolStripButton _previewButton = null!;
    private ToolStripButton _validateButton = null!;
    private ToolStripButton _backButton = null!;
    private ToolStripButton _forwardButton = null!;
    private ToolStripButton _refreshButton = null!;
    private bool _savingAll;

    /// <summary>The Studio-level toolbar, below the menu strip and outside the editor dock panel.</summary>
    internal ToolStrip StudioToolbar { get; private set; } = null!;

    private ToolStrip BuildToolbar()
    {
        var bar = new DpiToolStrip(48, 32)
        {
            Name = "StudioToolbar",
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden,
            // Enable native ToolStrip tooltips after theme application; the shared theme
            // otherwise replaces them with mouse-move tooltips on the whole strip.
            ShowItemToolTips = false
        };

        AddButton(
            bar,
            "WorkingDirectory",
            "Choose working directory",
            "folder",
            ChooseDirectory);

        _refreshButton = AddButton(
            bar,
            "Refresh",
            "Refresh working directory",
            "refresh",
            async () => await RefreshWorkingDirectoryAsync());

        bar.Items.Add(new ToolStripSeparator());

        _newToolbarButton = new ToolStripDropDownButton
        {
            Name = "New",
            AutoToolTip = false,
            AutoSize = false,
            DisplayStyle = ToolStripItemDisplayStyle.Image,
            ToolTipText = "New document (choose a Gondwana format)",
            AccessibleName = "New document"
        };

        bar.Items.Add(_newToolbarButton);
        bar.SetGlyph(_newToolbarButton, pixels => ToolbarGlyphs.Studio("new", pixels, ToolingAppearance.Palette));

        AddButton(
            bar,
            "Open",
            "Open documents (Ctrl+O)",
            "open",
            OpenFiles);

        bar.Items.Add(new ToolStripSeparator());

        _saveButton = AddButton(
            bar,
            "Save",
            "Save active document (Ctrl+S)",
            "save",
            async () => await SaveActiveDocument());

        _saveAllButton = AddButton(
            bar,
            "SaveAll",
            "Save all modified documents (Ctrl+Alt+S)",
            "save-all",
            async () => await SaveAllDocuments());

        _saveAsButton = AddButton(
            bar,
            "SaveAs",
            "Save active document as a new file (Ctrl+Shift+S)",
            "save-as",
            async () => await SaveActiveDocument(saveAs: true));

        bar.Items.Add(new ToolStripSeparator());

        _previewButton = AddButton(
            bar,
            "Preview",
            "View active scene in Scene Viewer",
            "preview",
            async () =>
            {
                if (ActiveDocument?.Document.Editor is SceneEditorControl scene)
                    await scene.ViewSceneAsync();
            },
            showText: true);

        _validateButton = AddButton(
            bar,
            "Validate",
            "Validate active document",
            "validate",
            () => ValidateActiveDocument(),
            showText: true);

        bar.Items.Add(new ToolStripSeparator());
        _backButton = AddButton(bar, "Back", "Navigate backward", "back", () => NavigateDocumentHistory(-1));
        _forwardButton = AddButton(bar, "Forward", "Navigate forward", "forward", () => NavigateDocumentHistory(1));
        _backButton.Enabled = false;
        _forwardButton.Enabled = false;

        _saveButton.Enabled = false;
        _saveAsButton.Enabled = false;
        _saveAllButton.Enabled = false;
        _previewButton.Enabled = false;
        _validateButton.Enabled = false;
        _saveAllMenuItem.Enabled = false;
        return bar;
    }

    private ToolStripButton AddButton(
        DpiToolStrip bar,
        string name,
        string tooltip,
        string glyph,
        Action action,
        bool showText = false)
    {
        var button = new ToolStripButton
        {
            Name = name,
            Text = showText ? name : string.Empty,
            AutoToolTip = false,
            AutoSize = false,
            DisplayStyle = showText ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            ToolTipText = tooltip,
            AccessibleName = tooltip
        };

        button.Click += (_, _) => action();
        bar.Items.Add(button);
        bar.SetGlyph(button, pixels => ToolbarGlyphs.Studio(glyph, pixels, ToolingAppearance.Palette));
        return button;
    }

    private void ToolbarDocumentChanged(object? sender, EventArgs e) => UpdateToolbarState();

    private void UpdateToolbarState()
    {
        if (_disposed || IsDisposed || _saveButton is null)
            return;

        var active = ActiveDocument;
        bool hasActive = active is { IsDisposed: false };
        _saveButton.Enabled = hasActive;
        _saveAsButton.Enabled = hasActive;
        _previewButton.Enabled = hasActive && active!.Document.Editor is SceneEditorControl;
        // Archive editors have no definition validator or Validation pane.
        _validateButton.Enabled = hasActive && active!.Document.Kind != "asset";
        // A focused PropertyGrid can have uncommitted edits while its model still reports clean.
        // Keep Save All invokable with open documents; its handler commits edits before checking dirty state.
        bool hasDocuments = _documents.Any(document => !document.IsDisposed);
        _saveAllButton.Enabled = !_savingAll && hasDocuments;
        _saveAllMenuItem.Enabled = !_savingAll && hasDocuments;
        _refreshButton.Enabled = !_startupPending && _workingDirectoryRefreshCancellation is null &&
                                 !_savingAll && !_cliMutation;
        UpdateNavigationButtons();
    }

    /// <summary>Saves modified documents sequentially, stopping at the first cancelled or failed save.</summary>
    /// <returns>True only when every modified document was saved.</returns>
    internal async Task<bool> SaveAllDocuments()
    {
        if (_savingAll || _cliMutation || _workingDirectoryRefreshCancellation is not null)
            return false;

        _savingAll = true;
        UpdateToolbarState();

        try
        {
            // A save may rebuild the browser directly or through the archive-reader gate.
            // Defer both paths until the batch completes, including partial saves and failures.
            var refreshBatch = Browser.DeferRefreshes();

            try
            {
                // The GAF editor owns a buffered snapshot. Saving it before any packed child
                // lets subsequent entry saves rebase against the updated archive, while
                // SaveArchive still detects genuine same-entry conflicts.
                foreach (var document in _documents.ToArray().OrderBy(item => item.Document.Kind == "asset" ? 0 : 1))
                {
                    // Do not depend on an ambient synchronization context surviving a save.
                    bool saved = InvokeRequired
                        ? await InvokeAsync<bool>(_ => new ValueTask<bool>(SaveModifiedDocument(document)), CancellationToken.None)
                        : await SaveModifiedDocument(document);

                    if (!saved)
                        return false;
                }

                // The last archive wait may have allowed a new edit in an earlier tab.
                bool AllSaved() => _documents.ToArray().All(IsCleanAfterCommit);
                return InvokeRequired ? await InvokeAsync(AllSaved) : AllSaved();
            }
            finally
            {
                // Disposing the scope may rebuild the native tree. Await that work on
                // the UI thread before returning, even on a partial save or conflict.
                await RunSaveUiAsync(refreshBatch.Dispose);
            }
        }
        catch (Exception ex)
        {
            await RunSaveUiAsync(() => ReportError(ex));
            return false;
        }
        finally
        {
            await RunSaveUiAsync(() =>
            {
                _savingAll = false;
                UpdateToolbarState();
            });
        }
    }

    private Task<bool> SaveModifiedDocument(StudioDockDocument document)
    {
        if (document.IsDisposed)
            return Task.FromResult(true);

        // The common save path commits pending fields before deciding whether this document needs writing.
        return SavedAndClean(document, SaveDocument(document, onlyIfDirty: true));
    }

    /// <summary>Runs the active editor's existing validation and reveals its diagnostics on failure.</summary>
    /// <returns>Validation errors, or null when no active document exists or pending edits cannot be committed.</returns>
    internal IReadOnlyList<string>? ValidateActiveDocument()
    {
        if (ActiveDocument is not { IsDisposed: false } document || document.Document.Kind == "asset")
            return null;

        try
        {
            if (!document.Document.CommitEdits())
                return null;

            var errors = document.Document.Validate();

            if (errors.Count == 0)
                _output.Log($"Info: Validation passed: {document.Document.Caption}");
            else
            {
                document.Document.ShowPane("Validation");
                _output.Log($"Error: Validation found {errors.Count} error(s): {document.Document.Caption}");

                foreach (var error in errors)
                    _output.Log("  Error: " + error);
            }

            return errors;
        }
        catch (Exception ex)
        {
            ReportError(ex);
            return null;
        }
    }
}
