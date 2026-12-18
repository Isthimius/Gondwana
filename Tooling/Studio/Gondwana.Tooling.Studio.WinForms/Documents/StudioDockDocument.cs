using System.ComponentModel;
using Gondwana.Tooling.Studio.Shared.WinForms;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

internal sealed class StudioDockDocument : DockContent
{
    internal StudioDocument Document { get; }
    internal StudioSaveCoordinator Saves { get; }
    internal DocumentClose CloseReview { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool CloseApproved { get; set; }

    private readonly Func<StudioDockDocument, Task<bool>> _confirmClose;
    private readonly Action<string> _log;
    private bool _closePending;
    private readonly Icon? _tabIcon;

    internal StudioDockDocument(StudioDocument document, Func<StudioDockDocument, Task<bool>> confirmClose,
        Action<string> log, Func<StudioDockDocument, DocumentClose> review)
    {
        Document = document;
        Saves = new(document);
        CloseReview = review(this);
        _confirmClose = confirmClose;
        _log = log;

        try
        {
            _tabIcon = StudioFileTypeIcons.CreateDocumentIcon(document.Extension, document.PluginAssetType);
            Icon = _tabIcon;
            DockAreas = DockAreas.Document | DockAreas.Float;
            Controls.Add(document.Editor);
            document.Changed += DocumentChanged;
            UpdateCaption();
        }
        catch
        {
            // The caller cannot dispose a tab whose first caption or parenting failed.
            Dispose();
            throw;
        }
    }

    internal void UpdateCaption()
    {
        Text = Document.Caption
               + (Document.Dirty() ? " *" : "")
               + (Document.ContentStale ? Document.Dirty() ? " [conflict]" : " [reload]" : "")
               + (Document.PreviewStale ? " [preview]" : "");

        ToolTipText = Document.Tooltip
                      + (Document.ContentStale
                          ? "\nThis entry changed. Use File > Reload document from disk, or Save As to retain your edits separately."
                          : "")
                      + (Document.PreviewStale ? "\nDependencies changed. Use File > Reload dependency previews." : "");

        if (Document.SourceProblem is { } problem)
            ToolTipText += "\n" + problem;
    }

    private void DocumentChanged(object? sender, EventArgs e) => UpdateCaption();

    /// <summary>Defers closing until the host approves saving or discarding the document's edits.</summary>
    /// <param name="e">Closing event whose cancellation flag is set while approval is pending or denied.</param>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);

        if (e.Cancel)
            return;

        if (CloseApproved)
        {
            if (_closePending && !CloseReview.StillApproved)
                e.Cancel = true;

            return;
        }

        if (_closePending)
        {
            e.Cancel = true;
            return;
        }

        var approval = _confirmClose(this);

        if (approval.IsCompleted)
        {
            e.Cancel = !approval.GetAwaiter().GetResult();
            return;
        }

        e.Cancel = true;
        _closePending = true;

        FinishCloseAsync(approval);
    }

    private async void FinishCloseAsync(Task<bool> approval)
    {
        try
        {
            if (await approval && !IsDisposed)
            {
                CloseApproved = true;
                Close();
            }
        }
        finally
        {
            _closePending = false;

            if (!IsDisposed)
                CloseApproved = false;
        }
    }

    /// <summary>Unsubscribes from document changes and disposes the owned document and dock content.</summary>
    /// <param name="disposing">Whether to release the managed document and controls.</param>
    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing)
            {
                Document.Changed -= DocumentChanged;
                Document.Dispose();
            }
        }
        catch (Exception error) when (Document.Kind == "plugin")
        {
            // An editor can throw before releasing its parent. Do not invoke the
            // same broken disposal callback again from the dock's base class.
            Controls.Remove(Document.Editor);
            _log($"Error: [Plugin] Closing '.{Document.Extension}' editor failed: {error}");
        }
        finally
        {
            try
            {
                base.Dispose(disposing);
            }
            finally
            {
                if (disposing)
                    _tabIcon?.Dispose();
            }
        }
    }
}
