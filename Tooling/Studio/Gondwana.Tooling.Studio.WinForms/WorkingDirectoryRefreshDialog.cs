using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

/// <summary>Describes the current refresh phase; a positive total is the actual work count for that phase.</summary>
internal sealed record WorkingDirectoryRefreshProgress(string Message, int Completed = 0, int Total = 0);

/// <summary>Shows refresh feedback while the Studio owner coordinates the asynchronous work.</summary>
internal sealed class WorkingDirectoryRefreshDialog : Form, IProgress<WorkingDirectoryRefreshProgress>
{
    private readonly SynchronizationContext _uiContext = new WindowsFormsSynchronizationContext();
    private readonly object _progressGate = new();
    private readonly Label _status;
    private readonly ProgressBar _progress;
    private WorkingDirectoryRefreshProgress? _pending;
    private bool _publicationQueued;
    private bool _reportingStopped;

    internal string StatusText => _status.Text;
    internal ProgressBarStyle ProgressStyle => _progress.Style;
    internal int ProgressValue => _progress.Value;
    internal int ProgressMaximum => _progress.Maximum;

    /// <summary>Creates the dialog and captures its owning UI thread before any background work begins.</summary>
    internal WorkingDirectoryRefreshDialog(string title = "Refreshing working directory")
    {
        Name = "WorkingDirectoryRefreshDialog";
        Text = title;
        AccessibleName = Text;
        Icon = ToolingBranding.CreateIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(520, 132);
        ShowInTaskbar = false;
        ControlBox = false;
        MaximizeBox = false;
        MinimizeBox = false;

        _status = new Label
        {
            Name = "RefreshStatus",
            AccessibleName = "Refresh status",
            Text = "Preparing to refresh the working directory…",
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 12)
        };

        _progress = new ProgressBar
        {
            Name = "RefreshProgress",
            AccessibleName = "Working directory refresh progress",
            Dock = DockStyle.Fill,
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 30,
            Margin = Padding.Empty
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 1,
            RowCount = 2
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.Controls.Add(_status, 0, 0);
        layout.Controls.Add(_progress, 0, 1);
        Controls.Add(layout);
        ToolingAppearance.Apply(this);
    }

    /// <summary>Retains the latest report and queues at most one UI publication, including for worker-thread callers.</summary>
    public void Report(WorkingDirectoryRefreshProgress value)
    {
        ArgumentNullException.ThrowIfNull(value);

        lock (_progressGate)
        {
            if (_reportingStopped)
                return;

            _pending = value;

            if (_publicationQueued)
                return;

            _publicationQueued = true;
        }

        try
        {
            _uiContext.Post(_ => PublishProgress(), null);
        }
        catch (InvalidOperationException) when (IsDisposed || Disposing)
        {
            StopReporting();
        }
    }

    /// <summary>Paints a startup status before constructing an editor on the owning UI thread.</summary>
    internal void ReportImmediately(WorkingDirectoryRefreshProgress value)
    {
        Report(value);
        PublishProgress();
        Update();
    }

    private void PublishProgress()
    {
        WorkingDirectoryRefreshProgress? value;

        lock (_progressGate)
        {
            if (_reportingStopped)
                return;

            value = _pending;
            _pending = null;
            _publicationQueued = false;
        }

        if (value is null || IsDisposed || Disposing)
            return;

        _status.Text = value.Message;

        if (value.Total > 0)
        {
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Maximum = value.Total;
            _progress.Value = Math.Clamp(value.Completed, 0, value.Total);
        }
        else
            _progress.Style = ProgressBarStyle.Marquee;
    }

    // The owning operation closes this window; Alt+F4 must not dismiss its feedback early.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        keyData == (Keys.Alt | Keys.F4) || base.ProcessCmdKey(ref msg, keyData);

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopReporting();
        base.OnFormClosed(e);
    }

    private void StopReporting()
    {
        lock (_progressGate)
        {
            _reportingStopped = true;
            _pending = null;
            _publicationQueued = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            StopReporting();

        base.Dispose(disposing);
    }
}
