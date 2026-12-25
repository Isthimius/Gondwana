using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

/// <summary>Hosts one command at a time with a bounded, selectable transcript.</summary>
internal sealed partial class CommandConsolePanel : UserControl
{
    private readonly RichTextBox _transcript;
    private readonly TextBox _input;
    private readonly ToolStripItem _run;
    private readonly ToolStripItem _stop;
    private readonly ToolStripButton _builder;
    private readonly ToolStripLabel _status = new("CLI not checked");
    private readonly Label _directory = new() { AutoSize = true, Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly System.Windows.Forms.Timer _drainTimer = new() { Interval = 50 };
    private readonly Font _consoleFont = new("Consolas", 9f);
    private readonly Func<bool> _hasDirtyDocuments;
    private readonly string _expectedVersion = typeof(MainForm).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    private CancellationTokenSource? _cancellation;
    private Task _execution = Task.CompletedTask;
    private string _workingDirectory = "";

    internal CommandConsolePanel(Func<bool> hasDirtyDocuments)
    {
        _hasDirtyDocuments = hasDirtyDocuments;
        Name = "CommandConsolePanel";

        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill };
        _run = ToolbarGlyphs.AddEditingButton(toolbar, "Run", ToolbarGlyphs.EditingCommand.Play, (_, _) => Start());
        _stop = ToolbarGlyphs.AddEditingButton(toolbar, "Stop", ToolbarGlyphs.EditingCommand.Stop, (_, _) => Cancel());
        ToolbarGlyphs.AddEditingButton(toolbar, "Copy", ToolbarGlyphs.EditingCommand.Duplicate, (_, _) => CopyTranscript());
        ToolbarGlyphs.AddEditingButton(toolbar, "Clear", ToolbarGlyphs.EditingCommand.Prune, (_, _) => ClearTranscript());
        _builder = new ToolStripButton("Builder", null, (_, _) => ShowBuilder())
        {
            ToolTipText = "Open the catalog-driven Command Builder"
        };
        ToolbarGlyphs.SetEditingGlyph(_builder, ToolbarGlyphs.EditingCommand.Properties, toolbar.ImageScalingSize.Width);
        toolbar.Items.Insert(2, _builder);
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(_status);

        _transcript = new RichTextBox
        {
            Name = "CommandTranscript",
            Dock = DockStyle.Fill,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Both,
            BackColor = ToolingAppearance.Palette.Background,
            ForeColor = ToolingAppearance.Palette.Foreground,
            Font = _consoleFont,
            BorderStyle = BorderStyle.FixedSingle
        };
        ToolingAppearance.PreserveColors(_transcript);

        _input = new TextBox
        {
            Name = "CommandInput",
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoSize = true,
            BorderStyle = BorderStyle.FixedSingle,
            Font = _consoleFont,
            AccessibleName = "Gondwana command",
            PlaceholderText = "commands",
            MaxLength = 8192
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (_searchHistory)
                    AcceptSuggestion();
                else
                    Start();
            }
        };

        var entry = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1
        };
        entry.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        entry.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        entry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        entry.Controls.Add(new Label { Text = "gondwana>", AutoSize = true, Anchor = AnchorStyles.Left, Font = _consoleFont }, 0, 0);
        entry.Controls.Add(_input, 1, 0);
        void SizePrompt() => entry.MinimumSize = new Size(0, _input.PreferredHeight + _input.Margin.Vertical);

        _input.FontChanged += (_, _) => SizePrompt();
        _input.DpiChangedAfterParent += (_, _) => SizePrompt();
        SizePrompt();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(2)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(toolbar, 0, 0);
        layout.Controls.Add(_directory, 0, 1);
        var transcriptHost = new Panel { Dock = DockStyle.Fill };
        transcriptHost.Controls.Add(_transcript);
        InitializeCompletion(transcriptHost, toolbar);
        InitializeIntegration(toolbar);
        layout.Controls.Add(transcriptHost, 0, 2);
        layout.Controls.Add(entry, 0, 3);
        Controls.Add(layout);
        _drainTimer.Tick += (_, _) => DrainOutput();
        AppendNotice("Gondwana Command Console. Enter 'commands' or 'help' to get started.", MessageSeverity.Info);
        AppendNotice("Commands use saved content. File changes require review and document-safety approval.", MessageSeverity.Info);
        UpdateControls();
    }

    internal void SetWorkingDirectory(string directory)
    {
        _workingDirectory = directory;
        DismissCompletion();
        RequestCompletion();
        _directory.Text = _cancellation is null ? directory : "Running in: " + _runningDirectory;
        UpdateControls();
    }

    private string _runningDirectory = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CliCatalogSnapshot? Catalog { get; private set; }

    internal void Start()
    {
        if (_searchHistory)
        {
            AcceptSuggestion();
            return;
        }

        if (_cancellation is not null || IsDisposed || Disposing || !Directory.Exists(_workingDirectory))
            return;

        string[] arguments;

        try
        {
            arguments = ConsoleCommandInput.Parse(_input.Text);

            if (arguments.Length == 0)
                return;
        }
        catch (FormatException ex)
        {
            AppendNotice(ex.Message, MessageSeverity.Error);
            return;
        }

        Start(arguments, preserveInput: false);
    }

    private void Start(string[] arguments, bool preserveInput)
    {
        if (_cancellation is not null || IsDisposed || Disposing || !Directory.Exists(_workingDirectory))
            return;

        DismissCompletion();

        // Do not echo raw command input; only retain successful non-sensitive commands.
        if (!preserveInput)
            SetInput("");

        _historyIndex = -1;
        _runningDirectory = _workingDirectory;
        _cancellation = new CancellationTokenSource();
        bool useCredentials = _credentials.Checked && !preserveInput;
        if (!preserveInput)
            _credentials.Checked = false;

        _execution = ExecuteAsync(arguments, _runningDirectory, _cancellation, recordHistory: !preserveInput, useCredentials);
    }

    private async Task ExecuteAsync(string[] arguments, string directory, CancellationTokenSource cancellation, bool recordHistory, bool useCredentials)
    {
        UpdateControls();
        _directory.Text = "Running in: " + directory;
        SetStatus("Checking CLI…", MessageSeverity.Info);
        ResetOutputState();
        _drainTimer.Start();
        IDisposable? mutation = null;

        try
        {
            if (!CliInstallation.TryLocate(AppContext.BaseDirectory, out string executable, out string? error))
            {
                AppendNotice(error!, MessageSeverity.Error);
                SetStatus("CLI unavailable", MessageSeverity.Error);
                return;
            }

            var runner = new CliProcessRunner(executable);

            using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token))
            {
                handshake.CancelAfter(TimeSpan.FromSeconds(15));
                Catalog = await Task.Run(
                    () => new CliCatalogClient(runner).ReadAsync(directory, _expectedVersion, handshake.Token),
                    handshake.Token);
            }

            if (IsDisposed || Disposing)
                return;

            cancellation.Token.ThrowIfCancellationRequested();
            var plan = ConsoleExecutionPolicy.Plan(Catalog, arguments);
            var prepared = PrepareCredentials(Catalog, plan, arguments, directory, useCredentials);
            cancellation.Token.ThrowIfCancellationRequested();

            if (plan.ChangesFiles)
            {
                if (PrepareMutation is null || RunMutation is null)
                    throw new InvalidOperationException("Studio document-safety integration is unavailable.");

                mutation = await PrepareMutation(string.Join(' ', arguments.Select(ConsoleCompletion.Quote)), directory, cancellation.Token);

                if (mutation is null)
                    throw new OperationCanceledException();
            }

            AppendCommand(plan.Label);

            if (prepared.Input is not null)
                AppendNotice("Protected invocation: raw output is withheld to prevent credential disclosure.", MessageSeverity.Warning);

            if (_hasDirtyDocuments())
                AppendNotice("Unsaved editor changes are not included.", MessageSeverity.Warning);

            SetStatus("Running — " + Catalog.CliVersion, MessageSeverity.Info);
            int columns = Math.Clamp(
                _transcript.ClientSize.Width / Math.Max(1, TextRenderer.MeasureText("M", _consoleFont, Size.Empty, TextFormatFlags.NoPadding).Width),
                40, 240);
            Task<CliProcessResult> Run() => Task.Run(() => prepared.Input is { } input
                ? runner.RunProtectedAsync(prepared.Arguments, directory, input, columns, cancellation.Token)
                : runner.RunDisplayAsync(prepared.Arguments, directory, QueueOutput, columns, cancellation.Token),
                cancellation.Token);

            var result = plan.ChangesFiles
                ? await RunMutation!(Run, cancellation.Token)
                : await Run();

            if (IsDisposed || Disposing)
                return;

            DrainOutput();

            if (recordHistory && !plan.ChangesFiles && prepared.Input is null && result.ExitCode == 0)
                RecordHistory(arguments);

            ReportExit(result.ExitCode, result.Elapsed, Catalog.CliVersion);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!IsDisposed && !Disposing)
            {
                DrainOutput();
                AppendNotice("Command cancelled. Cancellation is not rollback.", MessageSeverity.Warning);
                SetStatus("Cancelled", MessageSeverity.Warning);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
            {
                DrainOutput();
                AppendNotice(useCredentials ? "Protected invocation failed or was cancelled." :
                    ex is OperationCanceledException ? "Command cancelled or CLI discovery timed out." : ex.Message, MessageSeverity.Error);
                SetStatus("Failed", MessageSeverity.Error);
            }
        }
        finally
        {
            mutation?.Dispose();
            cancellation.Dispose();
            _cancellation = null;

            if (!IsDisposed && !Disposing)
            {
                _drainTimer.Stop();
                _directory.Text = _workingDirectory;
                UpdateControls();
            }
        }
    }

    internal void ReportExit(int exitCode, TimeSpan elapsed, string version)
    {
        var severity = exitCode == 0 ? MessageSeverity.Success : MessageSeverity.Error;
        string seconds = elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);
        AppendNotice($"Process exited with code {exitCode} ({seconds}s).", severity);
        SetStatus($"Exit {exitCode} — {version}", severity);
    }

    private void SetStatus(string text, MessageSeverity severity)
    {
        _status.Text = text;
        MessageColors.SetSeverity(_status, severity);
    }

    private void UpdateControls()
    {
        bool running = _cancellation is not null;
        _run.Enabled = !running && Directory.Exists(_workingDirectory);
        _stop.Enabled = running;
        _builder.Enabled = _run.Enabled;
        _credentials.Enabled = _run.Enabled;
        // Keep the focused prompt enabled while execution is in progress. Disabling
        // it would transfer keyboard focus to another pane and interrupt command entry.
        _input.ReadOnly = running;
    }

    private void ShowBuilder()
    {
        if (_cancellation is not null || IsDisposed || Disposing)
            return;

        DismissCompletion();

        if (!CliInstallation.TryLocate(AppContext.BaseDirectory, out string executable, out string? error))
        {
            AppendNotice(error!, MessageSeverity.Error);
            SetStatus("CLI unavailable", MessageSeverity.Error);
            return;
        }

        string directory = _workingDirectory;
        using var dialog = new CommandBuilderForm(directory, _input.Text, async token =>
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            return await Task.Run(() =>
            {
                var runner = new CliProcessRunner(executable);
                return new CliCatalogClient(runner).ReadAsync(directory, _expectedVersion, timeout.Token);
            }, timeout.Token).ConfigureAwait(false);
        });

        if (dialog.ShowDialog(this) != DialogResult.OK || IsDisposed || Disposing)
            return;

        // Insert and Execute share the normal prompt path; the fresh execution
        // handshake and safety gate remain authoritative.
        SetInput(dialog.CommandText);
        _historyIndex = -1;
        _input.Focus();

        if (dialog.ExecuteRequested)
            Start();
    }

    private void Cancel()
    {
        _cancellation?.Cancel();
    }

    internal async Task StopAndWaitAsync()
    {
        DismissCompletion();
        Cancel();
        await _execution;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (HandleCompletionKey(keyData))
            return true;

        if (keyData == (Keys.Control | Keys.L))
        {
            ClearTranscript();
            return true;
        }

        if (keyData == (Keys.Control | Keys.C) && _cancellation is not null &&
            (_input.Focused ? _input.SelectionLength == 0 : _transcript.SelectionLength == 0))
        {
            Cancel();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CopyTranscript()
    {
        string text = _transcript.SelectionLength > 0 ? _transcript.SelectedText : _transcript.Text;

        if (text.Length == 0)
            return;

        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException)
        {
            SetStatus("Clipboard unavailable", MessageSeverity.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Cancel();
            _drainTimer.Dispose();
            DisposeCompletion();

            foreach (var font in _styleFonts.Values)
                font.Dispose();

            _consoleFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
