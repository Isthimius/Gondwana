using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed partial class CommandBuilderForm
{
    private void AddField(BuilderCommand command, BuilderParameter parameter)
    {
        int row = _fields.RowCount++;
        _fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        string label = parameter.Name + (parameter.Required ? " *" : "");
        _fields.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);

        if (parameter.Sensitive)
        {
            _fields.Controls.Add(new Label { Text = "Use console credential prompt", AutoSize = true }, 1, row);
            AddFullWidthLabel(parameter.Description);
            return;
        }

        if (!parameter.TakesValue)
        {
            var flag = new CheckBox { Name = parameter.Name, Text = "Include", AutoSize = true, AccessibleName = label };
            flag.CheckedChanged += (_, _) => RefreshDraft();
            _readers.Add(parameter.Name, () => new(flag.Checked, []));
            _writers.Add(parameter.Name, value => flag.Checked = value.Included);
            _fields.Controls.Add(flag, 1, row);
        }
        else
        {
            var editor = CreateValueEditor(parameter, label);
            _fields.Controls.Add(editor, 1, row);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty
            };

            if (parameter.Kind is "file" or "file-or-directory" or "directory-or-archive")
                AddBrowseButton(actions, "File…", () => BrowseFile(parameter, editor));

            if (parameter.Kind is "directory" or "file-or-directory" or "directory-or-archive")
                AddBrowseButton(actions, "Folder…", () => BrowseDirectory(editor));

            if (parameter.Kind == "packed-entry")
            {
                var entries = new Button { Text = "Entries…", AutoSize = true };
                entries.Click += async (_, _) => await BrowseEntriesAsync(command, parameter, editor);
                actions.Controls.Add(entries);
            }

            CheckBox? include = null;

            if (parameter.ValueOptional && !parameter.Position.HasValue)
            {
                include = new CheckBox { Text = "Include", AutoSize = true, AccessibleName = "Include " + parameter.Name };
                include.CheckedChanged += (_, _) => RefreshDraft();
                actions.Controls.Add(include);
            }

            _fields.Controls.Add(actions, 2, row);
            _writers.Add(parameter.Name, value =>
            {
                if (include is not null)
                    include.Checked = value.Included;

                editor.Text = string.Join(parameter.Repeatable ? Environment.NewLine : "", value.Values);
            });
            _readers.Add(parameter.Name, () =>
            {
                var values = ReadValues(editor, parameter.Repeatable);
                return new(include?.Checked == true || values.Length > 0, values);
            });
        }

        string description = parameter.Description;

        if (parameter.DefaultValue is { Length: > 0 } defaultValue)
            description += " Default (when omitted): " + defaultValue + ".";

        if (parameter.Repeatable)
            description += " Enter one value per line.";

        if (parameter.Kind == "packed-entry")
            description += " Type an entry name prefix before selecting Entries… to narrow the first 100 matches.";

        if (description.Length > 0)
            AddFullWidthLabel(description);
    }

    private Control CreateValueEditor(BuilderParameter parameter, string label)
    {
        if (!parameter.Repeatable && parameter.Choices.Length > 0)
        {
            var choices = new ComboBox
            {
                Name = parameter.Name,
                AccessibleName = label,
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            choices.Items.Add("");
            choices.Items.AddRange(parameter.Choices);
            choices.SelectedIndex = 0;
            choices.SelectedIndexChanged += (_, _) => RefreshDraft();
            return choices;
        }

        var text = new TextBox
        {
            Name = parameter.Name,
            AccessibleName = label,
            Dock = DockStyle.Fill,
            Multiline = parameter.Repeatable,
            Height = parameter.Repeatable ? 58 : 23,
            ScrollBars = parameter.Repeatable ? ScrollBars.Vertical : ScrollBars.None,
            MaxLength = 8192,
            PlaceholderText = parameter.DefaultValue ?? ""
        };
        text.TextChanged += (_, _) => RefreshDraft();
        return text;
    }

    private void AddFullWidthLabel(string text)
    {
        int row = _fields.RowCount++;
        _fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var description = new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 8),
            MaximumSize = new Size(520, 0)
        };
        _fields.Controls.Add(description, 0, row);
        _fields.SetColumnSpan(description, 3);
    }

    private static string[] ReadValues(Control editor, bool repeatable)
    {
        if (repeatable && editor is TextBox text)
            return text.Lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();

        return string.IsNullOrWhiteSpace(editor.Text) ? [] : [editor.Text];
    }

    private static void AddBrowseButton(FlowLayoutPanel actions, string text, Action browse)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => browse();
        actions.Controls.Add(button);
    }

    private void BrowseFile(BuilderParameter parameter, Control editor)
    {
        string filter = parameter.Extensions.Length == 0
            ? "All files|*.*"
            : "Compatible files|" + string.Join(';', parameter.Extensions.Select(extension => "*" + extension)) + "|All files|*.*";
        using var dialog = new OpenFileDialog
        {
            Title = "Choose " + parameter.Name,
            InitialDirectory = _directory,
            Filter = filter,
            CheckFileExists = false,
            RestoreDirectory = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetEditorValue(editor, Path.GetRelativePath(_directory, dialog.FileName), parameter.Repeatable);
    }

    private void BrowseDirectory(Control editor)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose directory",
            UseDescriptionForTitle = true,
            SelectedPath = _directory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetEditorValue(editor, Path.GetRelativePath(_directory, dialog.SelectedPath), editor is TextBox { Multiline: true });
    }

    private static void SetEditorValue(Control editor, string value, bool repeatable)
    {
        if (repeatable && editor.Text.Length > 0)
            editor.Text += Environment.NewLine + value;
        else
            editor.Text = value;
    }

    private async Task BrowseEntriesAsync(BuilderCommand command, BuilderParameter parameter, Control editor)
    {
        if (_loadingEntries)
            return;

        var values = ReadFields().Where(pair => pair.Value.Included && pair.Value.Values.Length > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Values[0], StringComparer.Ordinal);
        string prefix = parameter.Repeatable && editor is TextBox text ? text.Lines.LastOrDefault() ?? "" : editor.Text;
        var context = new ConsoleValueContext(command.Name, parameter.Name, parameter.Kind, prefix,
            parameter.Extensions, values, parameter.ArchiveParameter, parameter.EntryType, parameter.EntryTypeParameter);
        _loadingEntries = true;
        _fields.Enabled = false;
        _commands.Enabled = false;
        _edit.Enabled = false;
        ValidatePreview();
        SetFeedback("Reading archive entry metadata…", MessageSeverity.Info);

        try
        {
            var token = _lifetime.Token;
            var entries = await Task.Run(() => ConsoleValueCompletion.Complete(context, _directory, token).ToArray(), token);

            if (IsDisposed || Disposing || token.IsCancellationRequested)
                return;

            if (entries.Length == 0)
            {
                ThemedMessageBox.Show(this, "No matching unprotected entries found. Check the archive and asset type, and shorten or clear the entry name prefix.",
                    "Archive entries", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var picker = new Form
            {
                Text = entries.Length == 100 ? "Choose archive entry — first 100 matches" : "Choose archive entry",
                Size = new Size(560, 360),
                StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false,
                MinimizeBox = false
            };
            var list = new ListBox
            {
                Dock = DockStyle.Fill,
                DisplayMember = nameof(ConsoleSuggestion.DisplayText),
                HorizontalScrollbar = true
            };
            list.Items.AddRange(entries);
            list.SelectedIndex = 0;
            var ok = new Button { Text = "Select", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            buttons.Controls.AddRange([cancel, ok]);
            picker.Controls.Add(list);
            picker.Controls.Add(buttons);
            picker.AcceptButton = ok;
            picker.CancelButton = cancel;
            ToolingAppearance.Apply(picker);

            if (picker.ShowDialog(this) == DialogResult.OK && list.SelectedItem is ConsoleSuggestion selected)
            {
                // For repeatable fields, complete the last (possibly empty) line
                // instead of appending a second copy of the partially typed value.
                if (parameter.Repeatable && editor is TextBox repeated)
                {
                    var lines = repeated.Lines;
                    repeated.Lines = lines.Length == 0 ? [selected.Text] : [.. lines[..^1], selected.Text];
                }
                else
                    SetEditorValue(editor, selected.Text, false);
            }
        }
        catch (OperationCanceledException)
        {
            // Closing the builder cancels entry discovery.
        }
        finally
        {
            _loadingEntries = false;

            if (!IsDisposed && !Disposing)
            {
                _fields.Enabled = !_edit.Checked;
                _commands.Enabled = true;
                _edit.Enabled = true;
                ValidatePreview();
            }
        }
    }
}
