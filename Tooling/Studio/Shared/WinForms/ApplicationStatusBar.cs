namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Lightweight status snapshot supplied by an active authoring control.</summary>
public interface IEditorStatusSource
{
    /// <summary>Current selection, counts, or preview information for the right side of the status bar.</summary>
    string StatusContext { get; }

    /// <summary>Latest editor-specific operation message, if one is available.</summary>
    string? StatusMessage => null;

    /// <summary>Describes the operation result independently of filenames and other user text.</summary>
    MessageSeverity StatusSeverity => MessageSeverity.Normal;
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
    private MessageSeverity _sourceSeverity;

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
        // Standalone save, reload and navigation callbacks accept Action<string>.
        // Match only their leading operation labels, never the contents of a path.
        var severity = message switch
        {
            "Reloaded from disk." => MessageSeverity.Success,
            _ when message.StartsWith("Saved: ", StringComparison.Ordinal) => MessageSeverity.Success,
            _ when message.StartsWith("Error: ", StringComparison.Ordinal) => MessageSeverity.Error,
            _ when message.StartsWith("Opened source in Studio: ", StringComparison.Ordinal) => MessageSeverity.Info,
            _ => MessageSeverity.Normal
        };

        Report(message, severity);
    }

    /// <summary>Reports an explicit outcome until the active editor or its own status changes.</summary>
    public void Report(string message, MessageSeverity severity)
    {
        RefreshStatus();
        ShowMessage(message, severity);
    }

    private void ShowMessage(string message, MessageSeverity severity)
    {
        _message.Text = message;
        MessageColors.SetSeverity(_message, severity);
    }

    /// <summary>Refreshes the active editor snapshot, also sampled on the UI thread for preview and selection changes.</summary>
    public void RefreshStatus()
    {
        if (IsDisposed || Disposing)
            return;

        var editor = _activeEditor();
        var source = editor is { IsDisposed: false, Disposing: false } ? editor as IEditorStatusSource : null;
        var message = source?.StatusMessage;
        var severity = source?.StatusSeverity ?? MessageSeverity.Normal;

        if (!ReferenceEquals(source, _source) || message != _sourceMessage || severity != _sourceSeverity)
        {
            _source = source;
            _sourceMessage = message;
            _sourceSeverity = severity;

            if (string.IsNullOrEmpty(message))
                ShowMessage("Ready", MessageSeverity.Normal);
            else
                ShowMessage(message, severity);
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
