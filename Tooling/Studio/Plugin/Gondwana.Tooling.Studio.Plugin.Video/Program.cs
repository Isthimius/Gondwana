using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.Plugin.Video;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        ToolingAppearance.Initialize();
        Application.Run(new VideoWindow(args.FirstOrDefault()));
    }
}

internal sealed class VideoWindow : Form
{
    private const string Filter = "Gondwana video (*.gvid)|*.gvid";
    private readonly UndoRedoMenu _undoRedo;
    private StudioDocument _document = null!;

    internal VideoWindow(string? path)
    {
        Width = 1150;
        Height = 720;
        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("File");
        _undoRedo = new(() => _document?.History, () => _document?.CommitEdits() == true);
        Disposed += (_, _) => _undoRedo.Dispose();
        menu.Items.Add(file);
        menu.Items.Add(_undoRedo.Menu);
        file.DropDownItems.Add(new ToolStripMenuItem("New", null, (_, _) => Open(null), Keys.Control | Keys.N));
        file.DropDownItems.Add(new ToolStripMenuItem("Open…", null, (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = Filter };

            if (dialog.ShowDialog(this) == DialogResult.OK)
                Open(dialog.FileName);
        }, Keys.Control | Keys.O));
        file.DropDownItems.Add(new ToolStripMenuItem("Save", null, (_, _) => Save(false), Keys.Control | Keys.S));
        file.DropDownItems.Add("Save As…", null, (_, _) => Save(true));
        menu.Items.Add("Show all panes", null, (_, _) => _document.ShowAllPanes());
        MainMenuStrip = menu;
        Controls.Add(menu);
        ToolingAppearance.Apply(this);
        Open(path);

        if (_document is null)
            Open(null);

        FormClosing += (_, args) => args.Cancel = !CanClose();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _undoRedo?.TryShortcut(this, keyData) == true || base.ProcessCmdKey(ref msg, keyData);

    private bool CanClose()
    {
        if (!_document.CommitEdits())
            return false;

        if (!_document.Dirty())
            return true;

        return MessageBox.Show(this, "Save changes to this video document?", Text, MessageBoxButtons.YesNoCancel) switch
        {
            DialogResult.Yes => Save(false),
            DialogResult.No => true,
            _ => false
        };
    }

    private void Open(string? path)
    {
        if (_document is not null && !CanClose())
            return;

        try
        {
            var editor = new VideoPlugin().GetEditors().Single();
            var next = editor.Open(Environment.CurrentDirectory, path is null ? null : Path.GetFullPath(path));
            _document?.Dispose();
            _document = next;
            _undoRedo.Refresh();
            Controls.Add(next.Editor);
            next.Editor.BringToFront();
            next.History!.Changed += (_, _) => UpdateCaption();
            UpdateCaption();
        }
        catch (Exception error) when (path is not null)
        {
            MessageBox.Show(this, error.Message, "Cannot open video document");
        }
    }

    private void UpdateCaption()
    {
        var name = Path.GetFileName(_document.Path()) ?? "Untitled.gvid";
        Text = name + (_document.Dirty() ? " *" : "") + " — Gondwana Video";
    }

    private bool Save(bool saveAs)
    {
        if (!_document.CommitEdits())
            return false;

        var path = _document.Path();

        if (saveAs || path is null)
        {
            using var dialog = new SaveFileDialog { Filter = Filter, DefaultExt = "gvid" };

            if (dialog.ShowDialog(this) != DialogResult.OK)
                return false;

            path = dialog.FileName;
        }

        try
        {
            _document.Save(path, false);
            UpdateCaption();
            return true;
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Cannot save video document");
            return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _document?.Dispose();

        base.Dispose(disposing);
    }
}
