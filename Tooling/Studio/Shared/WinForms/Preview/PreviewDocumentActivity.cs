using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Tracks the outer document, including split or floating documents that remain visible while inactive.</summary>
internal sealed class PreviewDocumentActivity : IDisposable
{
    private readonly UserControl _editor;
    private readonly Action<bool> _changed;
    private DockContent? _document;
    private DockPanel? _panel;
    private bool? _active;

    internal PreviewDocumentActivity(UserControl editor, Action<bool> changed)
    {
        _editor = editor;
        _changed = changed;
        editor.ParentChanged += Rebind;
        editor.Load += Rebind;
        editor.VisibleChanged += Rebind;
        editor.Disposed += EditorDisposed;
        Rebind(null, EventArgs.Empty);
    }

    private void Rebind(object? sender, EventArgs e)
    {
        var document = _editor.FindForm() as DockContent;
        var panel = document?.DockPanel;

        if (_panel != panel)
        {
            if (_panel is not null)
                _panel.ActiveDocumentChanged -= Refresh;

            _panel = panel;

            if (_panel is not null)
                _panel.ActiveDocumentChanged += Refresh;
        }

        _document = document;
        Refresh(null, EventArgs.Empty);
    }

    private void Refresh(object? sender, EventArgs e)
    {
        bool active = _editor.Visible && (_panel is null || _panel.ActiveDocument == _document);

        if (_active == active)
            return;

        _active = active;
        _changed(active);
    }

    private void EditorDisposed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        _editor.ParentChanged -= Rebind;
        _editor.Load -= Rebind;
        _editor.VisibleChanged -= Rebind;
        _editor.Disposed -= EditorDisposed;

        if (_panel is not null)
            _panel.ActiveDocumentChanged -= Refresh;

        _panel = null;
    }
}
