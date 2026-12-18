using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Editing;

/// <summary>An editor with an unapplied edit that precedes the next document-history undo.</summary>
public interface IPendingEditUndo
{
    bool HasPendingEdits { get; }
    void UndoPendingEdits();
}

internal interface IPendingEditSource : IPendingEditUndo
{
    event EventHandler? PendingEditsChanged;
}

/// <summary>Shared host routing. History remains in the active document and text input retains local undo.</summary>
public sealed class UndoRedoMenu : IDisposable
{
    // Register at the editor boundary: a child (notably PropertyGrid's internal
    // controls) may consume a command before it reaches a parent's ProcessCmdKey.
    public static IDisposable Route(Control editor, Func<EditHistory?> history, Func<bool> commit) =>
        new ShortcutFilter(editor, history, commit);

    private sealed class ShortcutFilter : IMessageFilter, IDisposable
    {
        private readonly Control _editor;
        private readonly Func<EditHistory?> _history;
        private readonly Func<bool> _commit;

        public ShortcutFilter(Control editor, Func<EditHistory?> history, Func<bool> commit)
        {
            _editor = editor;
            _history = history;
            _commit = commit;

            Application.AddMessageFilter(this);
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg != 0x100 || _editor.IsDisposed || !_editor.Enabled)
                return false;

            var target = Control.FromChildHandle(message.HWnd);

            if (target is null || (target != _editor && !_editor.Contains(target)))
                return false;

            return RouteShortcut(_editor, (Keys)(int)message.WParam | Control.ModifierKeys,
                _history(), _commit, _editor as IPendingEditUndo, _history, target);
        }

        public void Dispose() => Application.RemoveMessageFilter(this);
    }

    private readonly Func<EditHistory?> _history;
    private readonly Func<bool> _commit;
    private readonly Func<IPendingEditUndo?>? _pendingEditor;

    // Accelerators are registered by Route, not by these display labels. Registering
    // unconditional menu shortcuts would also intercept native text-editing undo.

    private readonly ToolStripMenuItem _undo = new("&Undo") { ShortcutKeyDisplayString = "Ctrl+Z" };
    private readonly ToolStripMenuItem _redo = new("&Redo") { ShortcutKeyDisplayString = "Ctrl+Y" };
    private EditHistory? _observed;
    private IPendingEditSource? _pendingSource;
    private bool _disposed;

    public ToolStripMenuItem Menu { get; } = new("&Edit");

    public UndoRedoMenu(Func<EditHistory?> history, Func<bool> commit) : this(history, commit, null) { }

    public UndoRedoMenu(Func<EditHistory?> history, Func<bool> commit, Func<IPendingEditUndo?>? pendingEditor)
    {
        _history = history;
        _commit = commit;
        _pendingEditor = pendingEditor;

        Menu.DropDownItems.AddRange([_undo, _redo]);
        Menu.DropDownOpening += (_, _) => Refresh();

        _undo.Click += (_, _) => Perform(redo: false);
        _redo.Click += (_, _) => Perform(redo: true);

        Refresh();
    }

    public void Refresh()
    {
        if (_disposed)
            return;

        var current = _history();

        if (!ReferenceEquals(current, _observed))
        {
            if (_observed is not null)
                _observed.Changed -= Changed;

            _observed = current;

            if (_observed is not null)
                _observed.Changed += Changed;
        }

        var editor = _pendingEditor?.Invoke();
        var source = editor as IPendingEditSource;

        if (!ReferenceEquals(_pendingSource, source))
        {
            if (_pendingSource is not null)
                _pendingSource.PendingEditsChanged -= Changed;

            _pendingSource = source;

            if (_pendingSource is not null)
                _pendingSource.PendingEditsChanged += Changed;
        }

        var focus = ClassifyFocus(MenuFocus(), out _);
        bool pending = editor?.HasPendingEdits == true;
        var undoTarget = UndoRedoPolicy.Target(current, false, false, focus, pending);
        var redoTarget = UndoRedoPolicy.Target(current, true, false, focus, pending);
        _undo.Enabled = undoTarget != UndoTarget.Unavailable;
        _redo.Enabled = redoTarget != UndoTarget.Unavailable;
        _undo.Text = undoTarget is UndoTarget.Draft or UndoTarget.Property
            ? "&Undo pending edit"
            : "&Undo" + (current?.UndoDescription is { } undo ? " " + undo : "");
        _redo.Text = "&Redo" + (redoTarget == UndoTarget.History && current?.RedoDescription is { } redo ? " " + redo : "");
    }

    private Control? MenuFocus() =>
        Menu.GetCurrentParent()?.FindForm() is { } form ? FocusedControl(form) : null;

    private void Perform(bool redo)
    {
        var history = _history();

        if (history is null)
            return;

        var editor = _pendingEditor?.Invoke();
        var focus = ClassifyFocus(MenuFocus(), out var grid);
        var target = UndoRedoPolicy.Target(history, redo, false, focus, editor?.HasPendingEdits == true);
        Func<bool> commit = target == UndoTarget.Property && grid is not null
            ? () => CommitProperty(grid, history)
            : _commit;
        UndoRedoPolicy.Execute(history, redo, target, commit, editor, _history);
        Refresh();
    }

    // A modified textbox can still commit the original value. In that case a focus or
    // validation handler may create the only history entry, which is not ours to undo.
    private bool CommitProperty(PropertyGrid grid, EditHistory history)
    {
        var before = history.Revision;
        long? propertyRevision = null;
        void Committed(object? sender, PropertyValueChangedEventArgs args) => propertyRevision ??= history.Revision;

        grid.PropertyValueChanged += Committed;

        try
        {
            if (!_commit())
                return false;

            if (propertyRevision == history.Revision)
                return true;

            if (history.Revision != before)
                System.Diagnostics.Trace.TraceWarning("Skipped pending Undo because history changed outside the property edit.");

            return false;
        }
        finally
        {
            grid.PropertyValueChanged -= Committed;
        }
    }

    private void Changed(object? sender, EventArgs e) => Refresh();

    // Host fallback uses the exact active-document binding used to display and execute Edit commands.
    internal bool TryShortcut(Control owner, Keys keys) =>
        RouteShortcut(owner, keys, _history(), _commit, _pendingEditor?.Invoke(), _history);

    public static bool TryShortcut(
        Control owner,
        Keys keys,
        EditHistory? history,
        Func<bool> commit) =>
        TryShortcut(owner, keys, history, commit, owner as IPendingEditUndo);

    public static bool TryShortcut(
        Control owner,
        Keys keys,
        EditHistory? history,
        Func<bool> commit,
        IPendingEditUndo? pendingEditor) =>
        RouteShortcut(owner, keys, history, commit, pendingEditor, null);

    private static bool RouteShortcut(Control owner, Keys keys, EditHistory? history, Func<bool> commit,
        IPendingEditUndo? pendingEditor, Func<EditHistory?>? current, Control? target = null)
    {
        if (!owner.Enabled || history is null)
            return false;

        bool redo = keys == (Keys.Control | Keys.Y) || keys == (Keys.Control | Keys.Shift | Keys.Z);

        if (!redo && keys != (Keys.Control | Keys.Z))
            return false;

        // The message filter has the native key recipient. Host overrides can only inspect current focus.
        var focus = target ?? FocusedControl(owner.FindForm() as Control ?? owner);
        var route = UndoRedoPolicy.Target(history, redo, true, ClassifyFocus(focus, out _), pendingEditor?.HasPendingEdits == true);

        if (route == UndoTarget.Native)
            return false;

        if (UndoRedoPolicy.Execute(history, redo, route, commit, pendingEditor, current) &&
            !focus.IsDisposed && focus.CanFocus && owner.ContainsFocus)
            focus.Focus();

        // Consume an unavailable command too. Bubbling must not replay a different history.
        return true;
    }

    private static Control FocusedControl(Control focus)
    {
        while (focus.Controls.Cast<Control>().FirstOrDefault(c => c.ContainsFocus) is { } child)
            focus = child;

        return focus;
    }

    private static EditFocus ClassifyFocus(Control? focus, out PropertyGrid? propertyGrid)
    {
        propertyGrid = null;

        if (focus is TextBoxBase { ReadOnly: false } text)
        {
            // A PropertyGrid hosts a TextBox even when the selected value is not being edited.
            for (var parent = focus.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent is PropertyGrid grid)
                {
                    propertyGrid = grid;
                    return text.Modified ? EditFocus.PropertyText : EditFocus.Navigation;
                }
            }

            return text.CanUndo ? EditFocus.Text : EditFocus.TextWithoutUndo;
        }

        return focus is ComboBox { DropDownStyle: not ComboBoxStyle.DropDownList } or UpDownBase or
            TreeView { SelectedNode.IsEditing: true } ? EditFocus.Text : EditFocus.Navigation;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_observed is not null)
            _observed.Changed -= Changed;

        if (_pendingSource is not null)
            _pendingSource.PendingEditsChanged -= Changed;

        _pendingSource = null;
        _observed = null;
        Menu.Dispose();
    }
}
