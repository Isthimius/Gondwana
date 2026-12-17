using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal interface IStandaloneDocument
{
    string? SessionPath { get; }
    EditorSourceMonitorController.Document? Sources { get; }
    bool CloseApproved { get; set; }
    bool ConfirmClose();
}

internal sealed record DefinitionSaveDialog(string Filter, Func<string> DefaultName, string ValidationPanel = "validation panel");

/// <summary>Owns tab registration, restore order and all-or-nothing close approval in the single-format tools.</summary>
internal sealed class StandaloneWorkspace<T> where T : DockContent, IStandaloneDocument
{
    private readonly Form _owner;
    private readonly DockPanel _dock;
    private readonly WorkspaceSessionController _session;
    private readonly List<T> _documents;
    private readonly Func<string> _directory;
    private readonly Func<T?> _active;

    internal StandaloneWorkspace(Form owner, DockPanel dock, WorkspaceSessionController session, List<T> documents,
        Func<string> directory, Func<T?> active)
    {
        _owner = owner;
        _dock = dock;
        _session = session;
        _documents = documents;
        _directory = directory;
        _active = active;
        owner.FormClosing += Close;
    }

    internal void Restore(string format, Action<string> setDirectory, Action<string> open, Action<string> reportError)
    {
        var messages = new List<string>();
        _session.Restore(
            [format],
            setDirectory,
            document => open(document.Path),
            path => Find(path)?.Activate(),
            messages.Add,
            reportError);

        WorkspaceSessionController.ShowStatus(_owner, messages);
    }

    internal T? Find(string path) => _documents.FirstOrDefault(document =>
        string.Equals(document.SessionPath, path, StringComparison.OrdinalIgnoreCase));

    internal void OpenDefinition(string path, Func<string, T> open, Action<Exception> showError,
        Action<T>? selectMember = null)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            var existing = Find(fullPath);
            var tab = existing ?? open(fullPath);

            if (existing is not null || selectMember is not null)
                tab.Activate();

            selectMember?.Invoke(tab);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            if (_session.IsRestoring)
                throw;

            showError(ex);
        }
    }

    internal T Show(T tab, Action refreshStatus, Action<T> monitor)
    {
        _documents.Add(tab);
        tab.Disposed += (_, _) => _documents.Remove(tab);

        try
        {
            tab.Show(_dock, DockState.Document);
            refreshStatus();
            monitor(tab);
            return tab;
        }
        catch
        {
            tab.Dispose();
            throw;
        }
    }

    internal bool SaveDefinition<TMember>(T tab, IDefinitionDocument<TMember> model, IDefinitionEditor<TMember> editor,
        bool saveAs, DefinitionSaveDialog dialog, Action refreshDirectory, Action<string> report,
        Action<Exception> showError, Action? refreshView = null, string? destination = null) where TMember : class
    {
        string caption = tab.Text.TrimEnd(' ', '*');

        try
        {
            void CommitFailed(Exception error, string? pane)
            {
                if (pane is not null)
                    editor.ShowPane(pane);

                showError(error);
            }

            if (!DefinitionSave.Commit(editor.CommitForSave(caption), CommitFailed, null, out _))
                return false;

            refreshView?.Invoke();
            string defaultName = dialog.DefaultName();
            string extension = Path.GetExtension(defaultName).TrimStart('.');

            if (destination is null && (saveAs || model.FilePath is null))
            {
                using var picker = new SaveFileDialog
                {
                    Filter = dialog.Filter,
                    DefaultExt = extension,
                    AddExtension = true,
                    InitialDirectory = model.BaseDirectory,
                    FileName = model.FilePath is null ? defaultName : Path.GetFileName(model.FilePath)
                };

                if (picker.ShowDialog(_owner) != DialogResult.OK)
                    return false;

                destination = picker.FileName;
            }

            void CheckOwner(string path)
            {
                if (Find(path) is { } other && other != tab)
                    throw new InvalidOperationException(
                        "That destination is already open in another document. Close it before overwriting it.");
            }

            bool AllowInvalid(IReadOnlyList<string> errors) => ThemedMessageBox.Show(
                _owner,
                $"This definition has validation errors. See the {dialog.ValidationPanel}. Save this invalid definition anyway?",
                "Validation failed",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;

            var plan = DefinitionSave.Prepare(destination ?? model.FilePath,
                path => DefinitionSave.HasExtension(path, extension), CheckOwner, editor.UpdateValidation, AllowInvalid);

            if (plan is null)
                return false;

            CheckOwner(plan.Destination);
            plan.Write(editor.Save, () => tab.Sources?.Saved());
            refreshView?.Invoke();
            refreshDirectory();
            report($"Saved: {plan.Destination}");
            return !model.IsDirty && !editor.HasPendingEdits;
        }
        catch (InvalidDataException ex)
        {
            editor.ShowPane("Validation");
            showError(SaveValidationError.Document(caption, ex));
            return false;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or InvalidOperationException or NotSupportedException)
        {
            if (tab.Sources?.SaveFailed(ex) != true)
                showError(ex);

            return false;
        }
    }

    private void Close(object? sender, FormClosingEventArgs args)
    {
        if (args.Cancel)
            return;

        foreach (var document in _documents.ToArray())
        {
            if (document.ConfirmClose())
                continue;

            args.Cancel = true;
            return;
        }

        _session.Save(_directory(),
            WorkspaceSessionController.DocumentOrder(_dock, _documents).Select(document => document.SessionPath),
            _active()?.SessionPath);

        foreach (var document in _documents)
            document.CloseApproved = true;
    }
}

internal static class StandaloneCommands
{
    internal static bool ConfirmSave<T>(T tab, string title, Func<T, bool, bool> save) where T : DockContent
    {
        var result = ThemedMessageBox.Show(
            tab,
            $"Save changes to {tab.Text.TrimEnd(' ', '*')}?",
            title,
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning);

        return result == DialogResult.No || result == DialogResult.Yes && save(tab, false);
    }

    internal static ToolStripMenuItem Add(ToolStripMenuItem menu, string label, Keys shortcut, Action action)
    {
        var item = new ToolStripMenuItem(label)
        {
            ShortcutKeys = shortcut,
            ForeColor = ToolingAppearance.Palette.Foreground
        };

        item.Click += (_, _) => action();
        menu.DropDownItems.Add(item);
        return item;
    }

    internal static void PopulateDirectory(TreeView tree, string directory, Action<TreeNode, string> fill)
    {
        tree.BeginUpdate();

        try
        {
            tree.Nodes.Clear();
            var root = new TreeNode(directory)
            {
                Tag = new DirectoryInfo(directory),
                ToolTipText = directory
            };

            tree.Nodes.Add(root);
            fill(root, directory);
            root.Expand();
        }
        finally
        {
            tree.EndUpdate();
        }
    }
}
