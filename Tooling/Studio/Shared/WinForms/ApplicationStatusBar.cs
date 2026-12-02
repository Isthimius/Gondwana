namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Lightweight status snapshot supplied by an active authoring control.</summary>
public interface IEditorStatusSource
{
    /// <summary>Current selection, counts, or preview information for the right side of the status bar.</summary>
    string StatusContext { get; }

    /// <summary>Latest editor-specific operation message, if one is available.</summary>
    string? StatusMessage => null;
}

/// <summary>A single, themed, application-level status bar shared by Studio and the standalone hosts.</summary>
public sealed class ApplicationStatusBar : StatusStrip
{
    private readonly Func<Control?> _activeEditor;
    private readonly ToolStripStatusLabel _message = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _context = new() { TextAlign = ContentAlignment.MiddleRight };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private IEditorStatusSource? _source;
    private string? _sourceMessage;

    /// <summary>Creates the status bar for the supplied active-editor lookup.</summary>
    public ApplicationStatusBar(Func<Control?> activeEditor)
    {
        _activeEditor = activeEditor ?? throw new ArgumentNullException(nameof(activeEditor));
        Name = "ApplicationStatusBar";
        Dock = DockStyle.Bottom;
        SizingGrip = false;
        Items.AddRange([_message, _context]);
        _timer.Tick += (_, _) => RefreshStatus();
        _timer.Start();
    }

    /// <summary>Reports an immediate application operation result without adding to the Output log.</summary>
    public void Report(string message)
    {
        RefreshStatus();
        _message.Text = message;
    }

    /// <summary>Refreshes the active editor snapshot, also sampled on the UI thread for preview and selection changes.</summary>
    public void RefreshStatus()
    {
        if (IsDisposed || Disposing)
            return;

        var editor = _activeEditor();
        var source = editor is { IsDisposed: false, Disposing: false } ? editor as IEditorStatusSource : null;
        var message = source?.StatusMessage;

        if (!ReferenceEquals(source, _source) || message != _sourceMessage)
        {
            _source = source;
            _sourceMessage = message;
            _message.Text = string.IsNullOrEmpty(message) ? "Ready" : message;
        }

        var context = source?.StatusContext ?? string.Empty;

        if (_context.Text != context)
            _context.Text = context;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _timer.Dispose();

        base.Dispose(disposing);
    }
}
