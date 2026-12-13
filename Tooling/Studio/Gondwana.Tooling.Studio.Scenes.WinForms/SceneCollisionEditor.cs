using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>One dialog edit, including any reference updates, is one undo step.</summary>
internal sealed class SceneCollisionEditor(SceneDocument document, SceneEditorControl? host, bool profiles) : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
            return value;

        var definition = document.Definition;
        var rules = new SceneCollisionRules(document, key => host?.ContentTemplate(key).Template?.CollisionProfileName);
        using var edit = document.History.BeginTransaction(profiles ? "Edit collision profiles" : "Edit collision groups");
        using var dialog = new CollisionDialog(rules, profiles,
            () => profiles ? SceneCollisionRules.Profiles(definition) : rules.Groups);
        if (service.ShowDialog(dialog) == DialogResult.OK && ReferenceEquals(document.Definition, definition))
            edit.Commit();
        return value;
    }

    private sealed record Member(string? Key, string Caption)
    {
        public override string ToString() => Caption;
    }

    private sealed class CollisionDialog : Form
    {
        private readonly SceneCollisionRules _rules;
        private readonly bool _profiles;
        private readonly Func<IEnumerable<string>> _names;
        private readonly ListBox _members = new() { AccessibleName = "Members", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        private readonly Label _heading = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false };
        private readonly TextBox _name = new() { AccessibleName = "Name", Dock = DockStyle.Fill };
        private readonly ComboBox _group = new() { AccessibleName = "Collision group", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckedListBox _targets = new()
        {
            AccessibleName = "Collides with",
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            CheckOnClick = true,
            HorizontalScrollbar = true
        };
        private readonly CheckBox _all = new() { Text = "All groups", AutoSize = true };
        private readonly Button _restore = new() { Text = "Restore built-in settings", AutoSize = true };
        private readonly Button _remove = new() { Text = "Remove", AutoSize = true };
        private readonly Label _help = new() { Dock = DockStyle.Fill, UseMnemonic = false };
        private readonly Label _error = new() { Dock = DockStyle.Fill, UseMnemonic = false, AutoSize = true };
        private int _index;
        private bool _loading;
        private bool _dirty;
        private string? _key;

        internal CollisionDialog(SceneCollisionRules rules, bool profiles, Func<IEnumerable<string>> names)
        {
            _rules = rules;
            _profiles = profiles;
            _names = names;
            Text = profiles ? "Collision profiles" : "Collision groups";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(820, profiles ? 540 : 340);
            MinimumSize = new Size(680, profiles ? 460 : 310);
            BuildLayout();

            foreach (string group in rules.Groups)
            {
                _group.Items.Add(group);
                _targets.Items.Add(group);
            }
            _members.SelectedIndexChanged += (_, _) => SelectMember();
            _name.TextChanged += (_, _) => MarkEdited();
            _group.SelectedIndexChanged += (_, _) => MarkEdited();
            _targets.ItemCheck += (_, _) => MarkEdited();
            _all.CheckedChanged += (_, _) =>
            {
                _targets.Enabled = !_all.Checked;
                MarkEdited();
            };
            _restore.Click += (_, _) =>
            {
                rules.RestoreProfile(_key!);
                Reload(_key);
            };
            _remove.Click += (_, _) => RemoveMember();
            ToolingAppearance.Apply(this);
            Reload(_names().First());
        }

        private void BuildLayout()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 2, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new Label { Text = "Members", AutoSize = true }, 0, 0);
            layout.Controls.Add(_heading, 1, 0);
            layout.Controls.Add(_members, 0, 1);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
            var add = new Button { Text = "Add", AutoSize = true };
            add.Click += (_, _) =>
            {
                if (SaveCurrent())
                {
                    Reload(null);
                    _name.Focus();
                }
            };
            actions.Controls.AddRange([add, _remove]);
            layout.Controls.Add(actions, 0, 2);
            layout.Controls.Add(_help, 1, 2);
            layout.Controls.Add(_error, 0, 3);
            layout.SetColumnSpan(_error, 2);

            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(fields, 1, 1);

            void Field(string label, Control control, string help, bool expand = false)
            {
                int row = fields.RowCount++;
                fields.RowStyles.Add(expand ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                if (label.Length > 0)
                    fields.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 0, row);
                fields.Controls.Add(control, 1, row);
                control.AccessibleDescription = help;
                control.Enter += (_, _) => _help.Text = help;
            }

            void Section(string title)
            {
                int row = fields.RowCount++;
                fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var heading = new Label { Text = title, Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 6, 0, 4) };
                fields.Controls.Add(heading, 0, row);
                fields.SetColumnSpan(heading, 2);
            }

            Section("Identity");
            Field("Name", _name, _profiles
                ? "Layers, tiles and sprites use this name to select the profile. Built-in names are fixed."
                : "Profiles use this name to identify a group of tiles and sprites. Built-in names are fixed.");
            Section("Collision");
            Field("Collision group", _group, "Tiles and sprites using this profile belong to the selected group.");
            Field("", _all, "Include every group, even groups added later. Clear this option to use the individual selections again.");
            Field("Collides with", _targets, "Both profiles must allow each other’s group. Leave all unchecked to target no groups.", expand: true);
            Field("", _restore, "Remove this scene’s changes to the built-in profile.");
            if (!_profiles)
                foreach (Control control in fields.Controls)
                    control.Visible = fields.GetRow(control) < 2;

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK", AutoSize = true };
            ok.Click += (_, _) =>
            {
                if (SaveCurrent())
                    DialogResult = DialogResult.OK;
            };
            buttons.Controls.AddRange([cancel, ok]);
            layout.Controls.Add(buttons, 1, 4);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private bool BuiltIn(string? name) => name is not null && (_profiles
            ? SceneCollisionRules.BuiltInProfile(name)
            : SceneCollisionRules.BuiltInGroup(name));

        private string Caption(string? key, string text, bool edited = false)
        {
            string origin = BuiltIn(key)
                ? (_profiles && (edited || _rules.Overridden(key!)) ? "Built-in · overridden" : "Built-in")
                : "Custom";
            if (string.IsNullOrWhiteSpace(text))
                text = _profiles ? "(new profile)" : "(new group)";
            return $"{text} · {origin}";
        }

        private void Reload(string? selected)
        {
            _loading = true;
            _members.BeginUpdate();
            try
            {
                _members.Items.Clear();
                foreach (string name in _names())
                    _members.Items.Add(new Member(name, Caption(name, name)));
                if (selected is null)
                    _members.Items.Add(new Member(null, Caption(null, "")));

                _members.SelectedItem = _members.Items.Cast<Member>().First(row => row.Key == selected);
                _index = _members.SelectedIndex;
                _key = selected;
                _name.Text = selected ?? "";
                _name.ReadOnly = BuiltIn(selected);
                _remove.Enabled = !_name.ReadOnly;
                _restore.Visible = _profiles && _name.ReadOnly;
                _restore.Enabled = _profiles && selected is not null && _rules.Overridden(selected);
                _heading.Text = _members.SelectedItem!.ToString();
                _help.Text = _name.AccessibleDescription;
                _error.Text = "";

                if (_profiles)
                {
                    var settings = selected is null ? null : _rules.Profile(selected);
                    _group.SelectedIndex = settings is null ? 0 : _group.FindStringExact(settings.CollisionGroup);
                    _all.Checked = settings?.CollidesWithAll == true;
                    for (int i = 0; i < _targets.Items.Count; i++)
                        _targets.SetItemChecked(i, settings?.CollidesWith.Contains((string)_targets.Items[i], StringComparer.OrdinalIgnoreCase) == true);
                }
                _dirty = selected is null;
            }
            finally
            {
                _members.EndUpdate();
                _loading = false;
            }
        }

        private void MarkEdited()
        {
            if (_loading)
                return;
            _dirty = true;
            _error.Text = "";
            _heading.Text = Caption(_key, _name.Text.Trim(), edited: true);
            if (_members.Items[_index]?.ToString() != _heading.Text)
            {
                _loading = true;
                try
                {
                    _members.Items[_index] = new Member(_key, _heading.Text);
                    _members.SelectedIndex = _index;
                }
                finally
                {
                    _loading = false;
                }
            }
            _restore.Enabled = _profiles && BuiltIn(_key);
        }

        private void SelectMember()
        {
            if (_loading || _members.SelectedIndex == _index || _members.SelectedItem is not Member selected)
                return;
            if (SaveCurrent())
                Reload(selected.Key);
            else
                _members.SelectedIndex = _index;
        }

        private bool SaveCurrent()
        {
            if (!_dirty)
                return true;

            try
            {
                if (_profiles)
                    _rules.SaveProfile(_key, new()
                    {
                        Name = _name.Text,
                        CollisionGroup = _group.SelectedItem as string ?? "",
                        CollidesWithAll = _all.Checked,
                        CollidesWith = _targets.CheckedItems.Cast<string>().ToList()
                    });
                else
                    _rules.SaveGroup(_key, _name.Text);
                _dirty = false;
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                _error.Text = ex.Message;
                return false;
            }
        }

        private void RemoveMember()
        {
            try
            {
                if (_key is not null)
                {
                    if (_profiles)
                        _rules.RemoveProfile(_key);
                    else
                        _rules.RemoveGroup(_key);
                }
                Reload(_names().ElementAtOrDefault(_index) ?? _names().Last());
            }
            catch (InvalidOperationException ex)
            {
                _error.Text = ex.Message;
            }
        }
    }
}
