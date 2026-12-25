namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal enum MessageSeverity { Normal, Info, Success, Warning, Error }

/// <summary>Read-only validation messages with theme-aware severity colors.</summary>
internal sealed class ValidationTextBox : RichTextBox
{
    internal ValidationTextBox()
    {
        Dock = DockStyle.Fill;
        ReadOnly = true;
        DetectUrls = false;
        HideSelection = false;
        ScrollBars = RichTextBoxScrollBars.Vertical;
        BackColor = ToolingAppearance.Palette.Background;
        ForeColor = ToolingAppearance.Palette.Foreground;
        AccessibleName = "Validation messages";

        // The control owns its message colors as well as its theme-specific background.
        ToolingAppearance.PreserveColors(this);
    }

    /// <summary>Replaces the diagnostic messages without changing their wording or order.</summary>
    internal void SetMessages(IEnumerable<string> messages) =>
        SetDiagnostics(messages.Select(message => (message, SeverityFor(message))), skipUnchanged: true);

    /// <summary>Colors complete messages without inserting severity tags into the text users copy.</summary>
    internal void SetDiagnostics(IEnumerable<(string Text, MessageSeverity Severity)> messages, bool skipUnchanged = false)
    {
        var lines = messages.Select(message => (Text: message.Text.ReplaceLineEndings("\n"), message.Severity)).ToArray();
        string updated = string.Join("\n", lines.Select(line => line.Text));

        if (skipUnchanged && Text == updated)
            return;

        int start = SelectionStart;
        int length = SelectionLength;
        Text = updated;
        int offset = 0;

        foreach (var (line, severity) in lines)
        {
            if (line.Length > 0)
            {
                Select(offset, line.Length);
                SelectionColor = ColorFor(severity, ToolingAppearance.Current);
            }

            offset += line.Length + 1;
        }

        int restoredStart = Math.Min(start, TextLength);
        Select(restoredStart, Math.Min(length, TextLength - restoredStart));

        if (SelectionLength == 0)
            SelectionColor = ForeColor;
    }

    /// <summary>Recognizes only leading severity markers, matching the Studio Output palette.</summary>
    private static MessageSeverity SeverityFor(string message)
    {
        var text = message.AsSpan().TrimStart();

        if (text.StartsWith("VALID:", StringComparison.OrdinalIgnoreCase))
            return MessageSeverity.Success;

        if (text.StartsWith("INFO:", StringComparison.OrdinalIgnoreCase))
            return MessageSeverity.Info;

        if (text.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase))
            return MessageSeverity.Warning;

        if (text.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            return MessageSeverity.Error;

        return MessageSeverity.Normal;
    }

    internal static Color ColorFor(string message, ToolingTheme theme) => ColorFor(SeverityFor(message), theme);

    private static Color ColorFor(MessageSeverity severity, ToolingTheme theme)
    {
        bool light = theme == ToolingTheme.Light;

        return severity switch
        {
            MessageSeverity.Success => light ? Color.FromArgb(0, 116, 48) : Color.FromArgb(112, 214, 134),
            MessageSeverity.Info => light ? Color.FromArgb(0, 86, 173) : Color.FromArgb(114, 186, 255),
            MessageSeverity.Warning => light ? Color.FromArgb(143, 95, 0) : Color.FromArgb(255, 206, 99),
            MessageSeverity.Error => light ? Color.FromArgb(178, 34, 34) : Color.FromArgb(255, 111, 112),
            _ => ToolingPalette.For(theme).Foreground
        };
    }
}
