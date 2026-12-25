using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Common review and credential prompts for physical asset operations.</summary>
internal static class AssetOperationDialog
{
    /// <summary>Creates a per-operation credential provider without sharing passwords between archives.</summary>
    /// <param name="owner">Dialog owner.</param>
    /// <param name="knownPasswords">Credentials already supplied by the host.</param>
    /// <returns>A provider that cancels the operation when its prompt is dismissed.</returns>
    internal static Func<string, string?> Credentials(
        IWin32Window owner,
        IReadOnlyDictionary<string, string?>? knownPasswords)
    {
        var passwords = new Dictionary<string, string?>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        if (knownPasswords is not null)
            foreach (var pair in knownPasswords)
                passwords.Add(Path.GetFullPath(pair.Key), pair.Value);

        return path =>
        {
            path = Path.GetFullPath(path);

            if (passwords.TryGetValue(path, out var password))
                return password;

            password = InputDialog.Show(
                owner,
                "Archive credential",
                $"Password for {path} (empty for none):",
                password: true);

            if (password is null)
                throw new OperationCanceledException();

            passwords[path] = string.IsNullOrEmpty(password) ? null : password;
            return passwords[path];
        };
    }

    /// <summary>Displays a read-only preview; cancellation is the default action.</summary>
    /// <param name="owner">Dialog owner.</param>
    /// <param name="title">Operation and persistence information.</param>
    /// <param name="lines">Prepared plan details.</param>
    /// <param name="action">Explicit commit button label.</param>
    /// <param name="blocker">An editor conflict that must be resolved before trying again.</param>
    /// <returns>Whether the user chose the commit button.</returns>
    internal static bool Review(
        IWin32Window owner,
        string title,
        IEnumerable<string> lines,
        string action,
        string? blocker = null)
    {
        int dpi = owner is Control control ? control.DeviceDpi : 96;
        using var preview = CreateReview(title, lines, action, dpi, blocker);
        return preview.ShowDialog(owner) == DialogResult.OK && blocker is null;
    }

    internal static Form CreateReview(string title, IEnumerable<string> lines, string action, int dpi, string? blocker = null)
    {
        int Px(int logical) => ToolbarSizing.Pixels(logical, dpi);

        var preview = new Form
        {
            Icon = ToolingBranding.CreateIcon(),
            Text = title,
            AutoScaleMode = AutoScaleMode.None,
            MinimumSize = new Size(Px(400), Px(220)),
            Size = new Size(950, 550),
            StartPosition = FormStartPosition.CenterParent
        };

        bool deleting = action is "Delete" or "Delete anyway…";
        TextBoxBase text = deleting
            ? new ValidationTextBox { AccessibleName = title, WordWrap = true }
            : new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = string.Join(Environment.NewLine, lines)
            };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(Px(10))
        };

        Button Choice(string label, DialogResult result) => new()
        {
            Text = label,
            DialogResult = result,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(Px(108), Px(36)),
            Margin = new Padding(Px(8), 0, 0, 0)
        };

        var cancel = Choice("Cancel", DialogResult.Cancel);
        var commit = Choice(action, DialogResult.OK);
        commit.Enabled = blocker is null;
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);

        if (deleting)
            ToolbarGlyphs.SetEditingGlyph(commit, ToolbarGlyphs.EditingCommand.Delete);

        buttons.Controls.AddRange([cancel, commit]);
        preview.Controls.Add(text);
        preview.Controls.Add(buttons);
        preview.CancelButton = cancel;
        preview.AcceptButton = cancel;
        ToolingAppearance.Apply(preview);

        if (text is ValidationTextBox review)
        {
            var messages = lines.Select(line => (line, DeleteSeverity(line)));

            if (blocker is not null)
                messages = messages.Prepend(($"Blocked: {blocker}", MessageSeverity.Error));

            review.SetDiagnostics(messages);
            review.ScrollToCaret();
        }

        return preview;
    }

    // Only inspect the plan's leading labels. Paths and selectors can contain severity words.
    private static MessageSeverity DeleteSeverity(string line) => line switch
    {
        _ when line.StartsWith("WILL BREAK:", StringComparison.Ordinal) ||
               line.StartsWith("Blocked:", StringComparison.Ordinal) => MessageSeverity.Error,
        _ when line.StartsWith("Delete:", StringComparison.Ordinal) ||
               line.StartsWith("Delete entire archive:", StringComparison.Ordinal) ||
               line.StartsWith("Deletion commits to disk.", StringComparison.Ordinal) => MessageSeverity.Warning,
        "No surviving inbound references found within the inspected scope." => MessageSeverity.Success,
        _ => MessageSeverity.Info
    };
}
