using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private readonly Dictionary<string, string?> _archivePasswords = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failedRestoreArchives = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _loadingDependencies;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action? BeforeArchiveInstall { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<StudioDocument, bool> ConfirmReload { get; set; } = model =>
        ThemedMessageBox.Show(
            $"Discard unsaved changes and reload {model.Caption}?",
            "Reload document",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning) == DialogResult.Yes;

    private StudioArchiveSnapshot ReadArchive(string path, string? password = null)
    {
        path = Path.GetFullPath(path);

        if (_session.IsRestoring && _failedRestoreArchives.Contains(path))
            throw new OperationCanceledException(
                $"Archive opening already failed or was cancelled during restoration: {path}. Open it manually to retry.");

        try
        {
            return ReadArchiveCore(path, password);
        }
        catch
        {
            // Suppress repeated authentication only for this startup restoration.
            // A missing/invalid definition entry must not suppress its valid siblings.
            if (_session.IsRestoring)
                _failedRestoreArchives.Add(path);

            throw;
        }
    }

    private StudioArchiveSnapshot ReadArchiveCore(string path, string? password)
    {
        path = Path.GetFullPath(path);

        if (!File.Exists(path))
            throw new FileNotFoundException("Archive not found.", path);

        if (password is null)
            _archivePasswords.TryGetValue(path, out password);

        try
        {
            var snapshot = StudioArchiveSnapshot.Open(path, password);
            _archivePasswords[path] = password;
            return snapshot;
        }
        catch
        {
            _archivePasswords.Remove(path);
            password = AssetPassword(path);

            if (password is null)
                throw new OperationCanceledException("Archive opening cancelled.");

            var snapshot = StudioArchiveSnapshot.Open(path, password);
            _archivePasswords[path] = password;
            return snapshot;
        }
    }

    private StudioDocument CreateModel(AssetLocation location, string? password)
    {
        if (!File.Exists(location.Path))
            throw new FileNotFoundException("Authoring file does not exist.", location.Path);

        string format = (location.AssetEntryName is null
                            ? _editors.Resolve(location.Path)
                            : StudioDocument.FormatFor(location.AssetType))
                        ?? throw new NotSupportedException($"Unsupported document: {location}");

        var dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _loadingDependencies = dependencies;

        try
        {
            StudioDocument model;

            if (location.AssetEntryName is not null || format == "gaf")
            {
                using var snapshot = ReadArchive(location.Path, password);

                var original = location.AssetEntryName is null
                    ? null
                    : StudioArchiveSnapshot.Entry(snapshot.Archive, location);

                model = _editors.Create(
                    format,
                    Path.GetDirectoryName(location.Path)!,
                    location.Path,
                    _packages,
                    archive: snapshot.Archive,
                    entryName: location.AssetEntryName);

                if (format == "gaf")
                    snapshot.Detach(); // the GAF editor owns this buffered snapshot

                model.ArchiveHash = snapshot.Hash;
                model.OriginalEntry = original;
                model.ArchivePassword = snapshot.Archive.Password;
                _archivePasswords[location.Path] = snapshot.Archive.Password;
            }
            else
                model = _editors.Create(
                    format,
                    Browser.WorkingDirectory,
                    location.Path,
                    _packages);

            model.DependencyArchives.UnionWith(dependencies);
            return model;
        }
        finally
        {
            _loadingDependencies = null;
        }
    }

    internal bool ReloadDocument(StudioDockDocument document)
    {
        return document.Document.Location is { } location &&
            document.CloseReview.Reload(() => ConfirmReload(document.Document), () => ReplaceDocument(document, location));
    }

    private bool ReplaceDocument(StudioDockDocument document, AssetLocation location)
    {
        StudioDocument? replacement = null;
        StudioDockDocument? opened = null;
        var active = ActiveDocument;
        var selected = document.Document.SelectedMember;
        var entry = (document.Document.Editor as IArchiveEntrySelection)?.SelectedEntry;
        var focused = FocusedControlPath(document.Document.Editor);

        float? zoom = document.Document.ReadZoom?.Invoke();

        try
        {
            foreach (var source in document.Document.Sources.Keys)
                _packages.Invalidate(source.Path);

            _packages.Invalidate(location.Path);
            replacement = CreateModel(location, document.Document.ArchivePassword);

            if (selected is not null)
                replacement.SelectMember(selected);

            opened = ShowDocument(replacement, document);
            replacement = null; // The new dock owns it now.

            opened.Document.RestoreZoom?.Invoke(zoom);

            if (opened.Document.Editor is IArchiveEntrySelection archive)
                archive.SelectEntry(entry);

            if (!EditorSourceMonitorController.TryCloseForReload(document, document.CloseReview, () => document.CloseApproved = true))
                return false;

            if (active is not null && active != document && !active.IsDisposed)
                active.Activate();
            else
                RestoreFocusedControl(opened.Document.Editor, focused);

            InvalidateDependencies();
            _statusBar.Report($"Reloaded: {opened.Document.Caption}", MessageSeverity.Success);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            ReportError(ex);
            return false;
        }
        finally
        {
            replacement?.Dispose();

            if (!document.IsDisposed)
            {
                // Replacement construction/show failed: restore the original registry and editor.
                document.CloseApproved = false;

                if (opened is not null)
                    opened.Dispose();

                _paths.Register(document);

                if (active == document)
                    document.Activate();
            }
        }
    }

    private static int[] FocusedControlPath(Control root)
    {
        var result = new List<int>();

        while (root.Controls.Cast<Control>().FirstOrDefault(c => c.ContainsFocus) is { } focused)
        {
            result.Add(root.Controls.IndexOf(focused));
            root = focused;
        }

        return result.ToArray();
    }

    private static void RestoreFocusedControl(Control root, int[] path)
    {
        foreach (var index in path)
        {
            if (index >= root.Controls.Count)
                break;

            root = root.Controls[index];
        }

        if (root.CanFocus)
            root.Focus();
    }

    internal void ReloadPreviews(StudioDockDocument document)
    {
        if (document.IsDisposed)
            return;

        RefreshSourceRegistrations(document);

        var previous = _loadingDependencies;
        _loadingDependencies = document.Document.DependencyArchives;

        try
        {
            document.Document.Subscriptions.ReloadPreviews(path => _archivePasswords.GetValueOrDefault(path),
                _packages.Invalidate, document.Document.ReloadPreviews, _packages,
                versions => RefreshSourceRegistrations(document, versions));
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            _loadingDependencies = previous;

            if (!document.IsDisposed)
                document.UpdateCaption();
        }
    }
}
