using System.Text;
using System.Xml;
using System.Xml.Linq;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

public sealed class PersistentDockContent(string persistenceId) : DockContent
{
    public string PersistenceId { get; } = persistenceId;

    /// <inheritdoc/>
    protected override string GetPersistString() => PersistenceId;
}

/// <summary>Uses DockPanelSuite's layout format and resolves only owned, existing panes.</summary>
public sealed class DockLayoutPersistence : IDisposable
{
    private readonly DockPanel _panel;
    private readonly DockLayoutStore _store;
    private readonly Dictionary<string, (PersistentDockContent Pane, Action Place)> _panes = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 400 };
    private byte[]? _observed;
    private byte[]? _saved;
    private bool _started;
    private bool _disposed;
    private bool _resetting;
    private double[] _defaultPortions = [];

    public DockLayoutPersistence(DockPanel panel, string profile)
    {
        _panel = panel;
        _store = new DockLayoutStore(profile);
        _timer.Tick += Observe;
    }

    public void Register(PersistentDockContent pane, Action place) =>
        _panes.Add(pane.PersistenceId, (pane, place));

    // Call after every expected pane and its default placement have been registered.
    public void Start()
    {
        if (_started)
            return;

        _defaultPortions =
        [
            _panel.DockLeftPortion, _panel.DockRightPortion,
            _panel.DockTopPortion, _panel.DockBottomPortion
        ];

        // Prevent DockPanelSuite from reactivating a focused child while reparenting.
        bool enabled = _panel.Enabled;
        _panel.Enabled = false;

        try
        {
            if (_store.Read() is { } bytes)
            {
                try
                {
                    Restore(bytes);
                }
                catch (Exception ex)
                {
                    DockLayoutStore.Warn(ex);
                    DetachForRestore();
                    PlaceDefaults();
                }
            }
            else
                PlaceDefaults();
        }
        finally
        {
            _panel.Enabled = enabled;
        }

        _started = true;
        _saved = _observed = Capture();
        _timer.Start();
    }

    private void Restore(byte[] bytes)
    {
        // Disallow DTDs before passing the XML to the library's older XML reader.
        using (var reader = XmlReader.Create(
                   new MemoryStream(bytes),
                   new XmlReaderSettings
                   {
                       DtdProcessing = DtdProcessing.Prohibit,
                       XmlResolver = null,
                       MaxCharactersInDocument = 4 * 1024 * 1024
                   }))
        {
            XDocument.Load(reader);
        }

        DetachForRestore();
        var resolved = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            using var stream = new MemoryStream(bytes);

            _panel.LoadFromXml(
                stream,
                id =>
                    _panes.TryGetValue(id, out var entry) && resolved.Add(id) ? entry.Pane : null);
        }
        finally
        {
            _panel.ResumeLayout(true, true);
        }

        foreach (var (id, entry) in _panes)
            if (!resolved.Contains(id) || entry.Pane.Pane is null)
                entry.Place();
    }

    private void DetachForRestore()
    {
        foreach (var content in _panel.Contents.Cast<IDockContent>().ToArray())
        {
            content.DockHandler.DockPanel = null;

            // A failed library load may leave temporary placeholders behind.
            if (!_panes.Values.Any(entry => ReferenceEquals(entry.Pane, content)))
                content.DockHandler.Form.Dispose();
        }

        foreach (var pane in _panel.Panes.ToArray())
            pane.Dispose();
    }

    private void PlaceDefaults()
    {
        _panel.DockLeftPortion = _defaultPortions[0];
        _panel.DockRightPortion = _defaultPortions[1];
        _panel.DockTopPortion = _defaultPortions[2];
        _panel.DockBottomPortion = _defaultPortions[3];

        foreach (var entry in _panes.Values)
            entry.Place();
    }

    public void Reset()
    {
        if (!_started || _disposed || _resetting)
            return;

        _resetting = true;

        try
        {
            RestoreDefaults();
        }
        finally
        {
            _resetting = false;
        }
    }

    private void RestoreDefaults()
    {
        // Keep open documents alive. Reset is layout-only, even with unsaved documents.
        var active = _panel.ActiveDocument;
        bool enabled = _panel.Enabled;

        try
        {
            _panel.Enabled = false;
            var documents = _panel.Contents.Cast<IDockContent>()
                .Where(content => !_panes.Values.Any(entry => ReferenceEquals(entry.Pane, content))).ToArray();

            foreach (var document in documents)
                document.DockHandler.DockPanel = null;

            // ContentRemoved can synchronously open and edit another document.
            // Only the initial XML restoration owns temporary placeholders. During
            // reset leave later arrivals and any panes they occupy attached.
            foreach (var entry in _panes.Values)
                entry.Pane.DockPanel = null;

            foreach (var pane in _panel.Panes.ToArray())
            {
                if (pane.Contents.Count == 0)
                    pane.Dispose();
            }

            PlaceDefaults();

            foreach (var document in documents)
            {
                if (!document.DockHandler.Form.IsDisposed)
                    document.DockHandler.Show(_panel, DockState.Document);
            }
        }
        finally
        {
            _panel.Enabled = enabled;
        }

        if (!_disposed && active?.DockHandler.DockPanel == _panel && !active.DockHandler.IsHidden)
            active.DockHandler.Activate();

        if (_disposed)
            return;

        _store.Delete();
        _saved = _observed = Capture();
    }

    private byte[] Capture()
    {
        using var stream = new MemoryStream();
        _panel.SaveAsXml(stream, Encoding.UTF8);
        var xml = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF'));

        // Keyboard focus is transient and must not make an unchanged sibling a writer.
        xml.Root!.SetAttributeValue("ActivePane", -1);
        xml.Root.SetAttributeValue("ActiveDocumentPane", -1);

        foreach (var comment in xml.Nodes().OfType<XComment>().ToArray())
            comment.Remove();

        // Documents are deliberately anonymous: no captions, paths, or runtime state.
        foreach (var content in xml.Root!.Element("Contents")!.Elements("Content"))
            if (!_panes.ContainsKey((string?)content.Attribute("PersistString") ?? ""))
                content.SetAttributeValue("PersistString", "ignored-document");

        return Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting));
    }

    // Sampling the library's small layout snapshot also catches splitter/tab changes
    // that do not raise DockStateChanged. Only stable changes result in disk writes.
    private void Observe(object? sender, EventArgs e)
    {
        if (_disposed || _resetting || !_panel.IsHandleCreated)
            return;

        try
        {
            var current = Capture();

            if (Equal(current, _observed) && !Equal(current, _saved) && _store.Write(current))
                _saved = current;

            _observed = current;
        }
        catch (Exception ex)
        {
            DockLayoutStore.Warn(ex);
        }
    }

    private static bool Equal(byte[] a, byte[]? b) => b is not null && a.AsSpan().SequenceEqual(b);

    /// <summary>Stops the layout timer and saves a changed layout when persistence was started and the dock panel is still available.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _timer.Tick -= Observe;
        _timer.Dispose();

        if (!_started || _panel.IsDisposed)
            return;

        try
        {
            var current = Capture();

            // An unchanged sibling must not overwrite the last editor the user rearranged.
            if (!Equal(current, _saved))
                _store.Write(current);
        }
        catch (Exception ex)
        {
            DockLayoutStore.Warn(ex);
        }
    }
}
