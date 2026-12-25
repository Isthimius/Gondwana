using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

/// <summary>Optional catalog-driven command editor. It never starts a process itself.</summary>
internal sealed partial class CommandBuilderForm : Form
{
    private readonly string _directory;
    private readonly Func<CancellationToken, Task<CliCatalogSnapshot>> _loadCatalog;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ComboBox _commands = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _description = new() { Dock = DockStyle.Fill, AutoSize = true };
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly TableLayoutPanel _fields = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
    private readonly CheckBox _edit = new() { Name = "CommandBuilderEdit", Text = "Edit generated command", AutoSize = true };
    private readonly TextBox _preview = new()
    {
        Name = "CommandBuilderPreview",
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        MaxLength = 8192
    };
    private readonly Label _feedback = new() { Name = "CommandBuilderFeedback", Dock = DockStyle.Fill, AutoSize = true };
    private readonly Button _insert = new() { Name = "CommandBuilderInsert", Text = "Insert Command", AutoSize = true, Enabled = false };
    private readonly Button _execute = new() { Name = "CommandBuilderExecute", Text = "Execute", AutoSize = true, Enabled = false };
    private readonly Dictionary<string, Func<BuilderValue>> _readers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action<BuilderValue>> _writers = new(StringComparer.Ordinal);
    private CliCatalogSnapshot? _catalog;
    private bool _rebuilding;
    private bool _loadingEntries;
    private BuilderDraft? _draft;

    internal CommandBuilderForm(
        string directory, string initialCommand, Func<CancellationToken, Task<CliCatalogSnapshot>> loadCatalog)
    {
        _directory = directory;
        _loadCatalog = loadCatalog;
        Text = "Gondwana Command Builder";
        Icon = ToolingBranding.CreateIcon();
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(780, 650);
        MinimumSize = new Size(570, 420);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(10) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _commands.Name = "CommandBuilderCommand";
        _commands.AccessibleName = "CLI command";
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.Controls.Add(new Label { Text = "Command:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        header.Controls.Add(_commands, 1, 0);
        header.Controls.Add(new Label { Text = "Working directory:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        header.Controls.Add(new Label { Text = directory, AutoEllipsis = true, Dock = DockStyle.Fill }, 1, 1);

        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _scroll.Controls.Add(_fields);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([cancel, _execute, _insert]);
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(_description, 0, 1);
        layout.Controls.Add(_scroll, 0, 2);
        layout.Controls.Add(_edit, 0, 3);
        layout.Controls.Add(_preview, 0, 4);
        layout.Controls.Add(_feedback, 0, 5);
        layout.Controls.Add(buttons, 0, 6);
        Controls.Add(layout);
        CancelButton = cancel;

        SetFeedback("Loading CLI catalog…", MessageSeverity.Info);
        _commands.Enabled = false;
        _edit.Enabled = false;
        _commands.SelectedIndexChanged += (_, _) => RebuildFields();
        _edit.CheckedChanged += (_, _) =>
        {
            _fields.Enabled = !_edit.Checked;
            _preview.ReadOnly = !_edit.Checked;

            if (!_edit.Checked)
                RefreshDraft();
            else
                ValidatePreview();
        };
        _preview.TextChanged += (_, _) => ValidatePreview();
        _insert.Click += (_, _) => Complete(execute: false);
        _execute.Click += (_, _) => Complete(execute: true);
        Shown += async (_, _) => await LoadAsync(initialCommand);
        ToolingAppearance.Apply(this);
    }

    internal string CommandText { get; private set; } = "";
    internal bool ExecuteRequested { get; private set; }

    private void SetFeedback(string text, MessageSeverity severity)
    {
        _feedback.Text = text;
        MessageColors.SetSeverity(_feedback, severity);
    }

    private async Task LoadAsync(string initialCommand)
    {
        try
        {
            var catalog = await _loadCatalog(_lifetime.Token);

            if (IsDisposed || Disposing || _lifetime.IsCancellationRequested)
                return;

            SetCatalog(catalog, initialCommand);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && !Disposing && !_lifetime.IsCancellationRequested)
                SetFeedback("CLI discovery timed out. Close and reopen the builder to retry.", MessageSeverity.Error);
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing && !_lifetime.IsCancellationRequested)
                SetFeedback("Matching CLI catalog unavailable. Build or install the matching Gondwana CLI.", MessageSeverity.Error);
        }
    }

    internal void SetCatalog(CliCatalogSnapshot catalog, string initialCommand)
    {
        _catalog = catalog;
        var commands = BuilderCommand.Read(catalog);
        _commands.Items.Clear();
        _commands.Items.AddRange(commands);
        string help = ConsoleCompletion.HelpCommand(catalog, initialCommand);
        string name = help.EndsWith(" --help", StringComparison.Ordinal) ? help[..^7] : help;
        var selected = commands.FirstOrDefault(command => command.Name == name);
        _commands.SelectedItem = selected ?? commands.FirstOrDefault();
        _commands.Enabled = commands.Length > 0;
        _edit.Enabled = commands.Length > 0;

        if (commands.Length == 0)
            SetFeedback("The CLI catalog has no commands available.", MessageSeverity.Warning);

        if (selected is null)
            return;

        var imported = CommandBuilderModel.Import(selected, initialCommand);

        if (imported is null)
        {
            SetFeedback("Existing arguments could not be represented safely. The original prompt is unchanged until you insert or execute.",
                MessageSeverity.Warning);
            return;
        }

        _rebuilding = true;

        try
        {
            foreach (var (parameter, value) in imported)
                _writers[parameter](value);
        }
        finally
        {
            _rebuilding = false;
            RefreshDraft();
        }
    }

    private void RebuildFields()
    {
        _rebuilding = true;
        _fields.SuspendLayout();

        try
        {
            _edit.Checked = false;
            _fields.Enabled = true;
            _readers.Clear();
            _writers.Clear();

            foreach (Control child in _fields.Controls.Cast<Control>().ToArray())
                child.Dispose();

            _fields.Controls.Clear();
            _fields.RowStyles.Clear();
            _fields.RowCount = 0;

            if (_commands.SelectedItem is not BuilderCommand command)
                return;

            _description.Text = command.Description + (!command.StudioAllowed
                ? " — Standalone CLI or help only"
                : command.Effect == "readOnly" ? " — Read-only" : " — Content changes require confirmation.");

            foreach (var parameter in command.Parameters)
                AddField(command, parameter);

            if (command.Parameters.Length == 0)
                AddFullWidthLabel("This command has no parameters.");

            ToolingAppearance.Apply(_fields);
        }
        finally
        {
            _fields.ResumeLayout();
            _rebuilding = false;
            RefreshDraft();
        }
    }

    private Dictionary<string, BuilderValue> ReadFields() =>
        _readers.ToDictionary(pair => pair.Key, pair => pair.Value(), StringComparer.Ordinal);

    private void RefreshDraft()
    {
        if (_rebuilding || _edit.Checked || _commands.SelectedItem is not BuilderCommand command)
            return;

        _draft = CommandBuilderModel.Build(command, ReadFields());
        _preview.Text = _draft.Text;
        ValidatePreview();
    }

    private void ValidatePreview()
    {
        _insert.Enabled = false;
        _execute.Enabled = false;

        if (_rebuilding || _catalog is null || _loadingEntries)
            return;

        if (!_edit.Checked && _draft is { Problems.Length: > 0 } draft)
        {
            SetFeedback(string.Join("  ", draft.Problems), MessageSeverity.Error);
            return;
        }

        if (_preview.Text.Length > _preview.MaxLength ||
            _preview.Text.Any(char.IsControl))
        {
            SetFeedback("Use one command line of at most 8,192 characters.", MessageSeverity.Error);
            return;
        }

        try
        {
            var arguments = ConsoleCommandInput.Parse(_preview.Text);
            ConsoleCommandInput.ValidateDraft(_catalog, arguments, requireReadOnly: false);
            _insert.Enabled = true;
            SetFeedback(_edit.Checked ? "Edited draft; CLI validates parameter values." : "Ready. CLI validates parameter values.",
                MessageSeverity.Info);

            try
            {
                var plan = ConsoleExecutionPolicy.Plan(_catalog, arguments);
                _execute.Enabled = true;

                if (plan.ChangesFiles)
                    SetFeedback("File-changing command. Execution requires review and document-safety approval.", MessageSeverity.Warning);
            }
            catch (InvalidOperationException ex)
            {
                SetFeedback("Insert for review only. " + ex.Message, MessageSeverity.Warning);
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            SetFeedback(ex.Message, MessageSeverity.Error);
        }
    }

    private void Complete(bool execute)
    {
        ValidatePreview();

        if (execute ? !_execute.Enabled : !_insert.Enabled)
            return;

        CommandText = _preview.Text;
        ExecuteRequested = execute;
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_lifetime.IsCancellationRequested)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        base.Dispose(disposing);
    }
}
