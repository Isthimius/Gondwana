using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Standalone host integration over the shared source monitor. All public operations run on the UI thread.</summary>
public sealed class EditorSourceMonitorController : IDisposable
{
    private readonly DocumentSourceMonitor _monitor = new();
    private readonly SynchronizationContext _ui = new WindowsFormsSynchronizationContext();
    private readonly HashSet<Document> _documents = [];
    private bool _disposed;
    private bool _enabled = true;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;

            foreach (var document in _documents.ToArray())
                document.Reconcile();
        }
    }

    public int RegistrationCount => _documents.Sum(d => d.Subscriptions.Active.Count);

    public Func<bool> ConfirmDiscard { get; set; } = () => ThemedMessageBox.Show(
        "Discard unsaved edits and reload from disk?",
        "Reload document",
        MessageBoxButtons.YesNo,
        MessageBoxIcon.Warning,
        MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    public Action<Exception> ReportError { get; set; } = ex => ThemedMessageBox.Show(
        ex.Message,
        "Document source",
        MessageBoxButtons.OK,
        MessageBoxIcon.Error);

    public Func<DialogResult> ChooseConflict { get; set; } = () => ThemedMessageBox.Show(
        "Your edits are retained.\n\nYes: Reload from Disk (confirm discard next)\nNo: Save As\nCancel: Keep My Edits (save remains protected)",
        "External content conflict",
        MessageBoxButtons.YesNoCancel,
        MessageBoxIcon.Warning);

    /// <summary>Construct/show the replacement before closing the original, preserving docking and activation.</summary>
    public static void Replace(DockContent original, Func<DockContent> create, Action approveClose)
    {
        var active = original.DockPanel?.ActiveDocument as DockContent;
        var focusPath = new List<int>();
        Control focused = original;

        while (focused.Controls.Cast<Control>().FirstOrDefault(c => c.ContainsFocus) is { } child)
        {
            focusPath.Add(focused.Controls.IndexOf(child));
            focused = child;
        }

        DockContent? replacement = null;

        try
        {
            replacement = create();

            if (original.Pane is { } pane)
                replacement.Show(pane, original);

            if (!TryCloseForReload(original, (original as IStandaloneDocument)?.CloseReview, approveClose))
                throw new OperationCanceledException("Reload was cancelled. The original document has been retained.");

            if (active is not null && active != original && !active.IsDisposed)
                active.Activate();
            else
            {
                replacement.Activate();
                Control target = replacement;

                foreach (var index in focusPath)
                {
                    if (index >= target.Controls.Count)
                        break;

                    target = target.Controls[index];
                }

                if (target.CanFocus)
                    target.Focus();
            }
        }
        catch
        {
            if (!original.IsDisposed && original is IStandaloneDocument tab)
                tab.CloseApproved = false;

            replacement?.Dispose();
            throw;
        }
    }

    internal static bool TryCloseForReload(DockContent original, DocumentClose? review, Action approveClose)
    {
        if (review is not null && !review.CanReplace)
            return false;

        // An existing FormClosing handler may edit the original or veto the close.
        // The replacement is provisional until the original actually releases ownership.
        original.FormClosing += Recheck;

        try
        {
            approveClose();
            original.Close();
            return original.IsDisposed;
        }
        finally
        {
            original.FormClosing -= Recheck;
        }

        void Recheck(object? sender, FormClosingEventArgs args)
        {
            if (review is not null && !review.CanReplace)
                args.Cancel = true;
        }
    }

    /// <summary>Format callbacks retain ownership of their existing models, serializers, previews, and save workflows.</summary>
    public sealed class Adapter
    {
        public required Func<AssetLocation?> Location { get; init; }
        public required Func<DocumentSourceVersion?> Accepted { get; init; }
        public required Func<bool> Dirty { get; init; }
        public required Func<bool> Commit { get; init; }
        public required Func<IEnumerable<(AssetLocation Location, byte[] Bytes)>> Roots { get; init; }
        public required Func<AssetLocation> ReferenceOwner { get; init; }
        public Func<string>? SourceReferenceSignature { get; init; }
        public required Action Reload { get; init; }
        public required Action SaveAs { get; init; }
        public required Func<bool> RefreshPreviews { get; init; }
        public Action<string> Invalidate { get; init; } = _ => { };
        internal Gondwana.Tooling.Tilesheets.Sources.AssetPackageCatalog? Packages { get; init; }
        public Func<string, string?> Password { get; init; } = _ => null;
        public bool Archive { get; init; }
    }

    public Document Register(DockContent tab, Adapter adapter)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var document = new Document(this, tab, adapter);
        _documents.Add(document);
        document.Reconcile();
        return document;
    }

    public void Verify()
    {
        foreach (var document in _documents.ToArray())
            document.Verify();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        foreach (var document in _documents.ToArray())
            document.Dispose();

        _monitor.Dispose();
    }

    /// <summary>One dock's source subscriptions and conflict state; disposal does not dispose the author's document.</summary>
    public sealed class Document : IDisposable
    {
        private readonly EditorSourceMonitorController _owner;
        private readonly DockContent _tab;
        private readonly Adapter _adapter;

        internal DocumentSubscriptions Subscriptions { get; } = new();
        private readonly Dictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);
        private readonly ContextMenuStrip _menu = new();
        private bool _disposed, _caption;
        public bool ContentStale => Subscriptions.Conflict.IsStale;
        public bool PreviewStale => Subscriptions.PreviewStale;
        public string? Problem => Subscriptions.Problem;

        private string? Password(string path)
        {
            if (_adapter.Password(path) is { } password)
                _passwords[path] = password;

            return _passwords.GetValueOrDefault(path);
        }

        internal Document(EditorSourceMonitorController owner, DockContent tab, Adapter adapter)
        {
            _owner = owner;
            _tab = tab;
            _adapter = adapter;
            _menu.Items.Add("Reload from Disk", null, (_, _) => Reload());
            _menu.Items.Add("Keep My Edits", null, (_, _) => UpdateCaption());
            _menu.Items.Add("Save As...", null, (_, _) => _adapter.SaveAs());
            _menu.Items.Add("Reload dependency previews", null, (_, _) => RefreshPreviews());
            _menu.Items.Add("Check sources now", null, (_, _) => _owner.Verify());

            var automatic = new ToolStripMenuItem("Monitor external changes")
            { Checked = owner.Enabled, CheckOnClick = true };

            automatic.CheckedChanged += (_, _) => owner.Enabled = automatic.Checked;
            _menu.Items.Add(automatic);
            _menu.Opening += (_, _) => automatic.Checked = owner.Enabled;
            tab.TabPageContextMenuStrip = _menu;
            tab.TextChanged += CaptionChanged;
            tab.Disposed += Closed;
        }

        public void Changed(object? sender, EventArgs e)
        {
            UpdateCaption();

            Subscriptions.Changed(_owner._ui, _adapter.SourceReferenceSignature, () => Reconcile());
        }

        public void Saved()
        {
            Subscriptions.Conflict.Clear();
            Reconcile(); // The adapter supplies the serializer's exact installed version, never a fresh disk read.
            UpdateCaption();
        }

        internal void Verify()
        {
            Reconcile();

            if (_owner.Enabled)
            {
                foreach (var source in Subscriptions.Active.Values.ToArray())
                    source.Verify();

                return;
            }

            // Opt-out releases watchers; an explicit check remains available and never accepts disk versions.
            if (_adapter.Location() is { } primary && _adapter.Accepted() is { } accepted)
                Check(primary, accepted, DocumentSourceRole.Primary);

            foreach (var (location, baseline) in Subscriptions.Dependencies)
                Check(location, baseline, DocumentSourceRole.Dependency);

            void Check(AssetLocation location, DocumentSourceVersion baseline, DocumentSourceRole role)
            {
                var current = DocumentSourceVersion.Read(location, Password(location.Path));

                var kind = current.Status == DocumentSourceStatus.Missing ? DocumentSourceChangeKind.Deleted :
                    current.Status == DocumentSourceStatus.Inaccessible ? DocumentSourceChangeKind.Inaccessible :
                    current.ContentHash != baseline.ContentHash ? DocumentSourceChangeKind.ContentChanged :
                    current.PhysicalHash != baseline.PhysicalHash ? DocumentSourceChangeKind.ContainerChanged :
                    DocumentSourceChangeKind.Unchanged;

                Observe(
                    new(
                        location,
                        role,
                        kind,
                        baseline,
                        current));
            }
        }

        internal void Reconcile(IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? refreshed = null)
        {
            if (_disposed)
                return;

            var inventory = SourceInventory.Read(_adapter.ReferenceOwner, _adapter.Roots, _adapter.Archive,
                Password, Subscriptions.CaptureDependencies(), refreshed);
            var primary = _adapter.Location();
            var accepted = _adapter.Accepted();
            bool recovered = ContentStale && primary is not null && accepted is not null &&
                DocumentSourceVersion.Read(primary, Password(primary.Path)) == accepted;

            Subscriptions.Install(inventory, primary, accepted, _adapter.SourceReferenceSignature?.Invoke(),
                recovered, _owner.Enabled ? _owner._monitor : null, _owner._ui,
                location => Directory.Exists(Path.GetDirectoryName(location.Path)),
                (location, _) => Password(location.Path), Observe);
            UpdateCaption();
        }

        private void Observe(DocumentSourceChange change)
        {
            Subscriptions.Observe(change, _adapter.Accepted());
            _adapter.Invalidate(change.Location.Path);
            UpdateCaption();
        }

        /// <summary>Shows conflict actions once per external version after an explicit failed save, never from a watcher.</summary>
        public bool SaveFailed(Exception exception)
        {
            if (_adapter.Location() is not { } location || _adapter.Accepted() is not { } accepted)
                return false;

            var change = DefinitionSave.Conflict(exception, location, accepted, Password(location.Path));

            if (change is null)
                return false;

            Observe(change);

            if (!Subscriptions.Conflict.RequestPrompt(change))
                return true;

            _owner._ui.Post(
                _ =>
                {
                    if (_disposed || !Subscriptions.Conflict.IsCurrentPrompt(change) ||
                        !DocumentSourceDependencies.Comparer.Equals(location, _adapter.Location()) ||
                        _adapter.Accepted() != accepted)
                        return;

                    var choice = _owner.ChooseConflict();

                    if (choice == DialogResult.Yes)
                        Reload();
                    else if (choice == DialogResult.No)
                        _adapter.SaveAs();
                },
                null);

            return true;
        }

        public void Reload()
        {
            if (_disposed)
                return;

            try
            {
                var review = (_tab as IStandaloneDocument)?.CloseReview ??
                    new DocumentClose(() => _disposed, _adapter.Dirty, _adapter.Commit, () => DialogResult.Cancel,
                        () => Task.FromResult(false));

                review.Reload(_owner.ConfirmDiscard, () =>
                {
                    _adapter.Reload();
                    return true;
                });
            }
            catch (OperationCanceledException)
            {
                // The original tab and its edits remain available.
            }
            catch (Exception ex)
            {
                _owner.ReportError(ex);
            }
        }

        public void RefreshPreviews()
        {
            if (_disposed)
                return;

            Reconcile();

            try
            {
                Subscriptions.ReloadPreviews(Password, _adapter.Invalidate, _adapter.RefreshPreviews,
                    _adapter.Packages, Reconcile);
            }
            catch (Exception ex)
            {
                _owner.ReportError(ex);
            }

            UpdateCaption();
        }

        private void CaptionChanged(object? sender, EventArgs e) => UpdateCaption();

        private void UpdateCaption()
        {
            if (_disposed || _caption)
                return;

            _caption = true;

            try
            {
                var text = _tab.Text.Replace(" [reload]", "").Replace(" [conflict]", "").Replace(" [preview]", "");

                _tab.Text = text + (ContentStale ? _adapter.Dirty() ? " [conflict]" : " [reload]" : "") +
                            (PreviewStale ? " [preview]" : "");

                _tab.TabText = _tab.Text;

                _tab.ToolTipText = (_adapter.Location()?.ToString() ?? "Unsaved document") +
                                   (Problem is null ? "" : "\n" + Problem);
            }
            finally
            {
                _caption = false;
            }
        }

        private void Closed(object? sender, EventArgs e) => Dispose();

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _tab.TextChanged -= CaptionChanged;
            _tab.Disposed -= Closed;
            Subscriptions.Dispose();
            _passwords.Clear();
            _menu.Dispose();
            _owner._documents.Remove(this);
        }
    }
}
