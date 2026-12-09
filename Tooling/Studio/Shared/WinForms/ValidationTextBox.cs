namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Read-only validation messages with theme-aware, leading-severity colors.</summary>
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
    internal void SetMessages(IEnumerable<string> messages)
    {
        var lines = messages.Select(message => message.ReplaceLineEndings("\n")).ToArray();
        string updated = string.Join("\n", lines);

        if (Text == updated)
            return;

        int start = SelectionStart;
        int length = SelectionLength;
        Text = updated;
        int offset = 0;

        foreach (string line in lines)
        {
            if (line.Length > 0)
            {
                Select(offset, line.Length);
                SelectionColor = ColorFor(line, ToolingAppearance.Current);
            }

            offset += line.Length + 1;
        }

        int restoredStart = Math.Min(start, TextLength);
        Select(restoredStart, Math.Min(length, TextLength - restoredStart));

        if (SelectionLength == 0)
            SelectionColor = ForeColor;
    }

    /// <summary>Recognizes only leading severity markers, matching the Studio Output palette.</summary>
    internal static Color ColorFor(string message, ToolingTheme theme)
    {
        var text = message.AsSpan().TrimStart();
        bool light = theme == ToolingTheme.Light;

        if (text.StartsWith("VALID:", StringComparison.OrdinalIgnoreCase))
            return light ? Color.FromArgb(0, 116, 48) : Color.FromArgb(112, 214, 134);

        if (text.StartsWith("INFO:", StringComparison.OrdinalIgnoreCase))
            return light ? Color.FromArgb(0, 86, 173) : Color.FromArgb(114, 186, 255);

        if (text.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase))
            return light ? Color.FromArgb(143, 95, 0) : Color.FromArgb(255, 206, 99);

        if (text.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            return light ? Color.FromArgb(178, 34, 34) : Color.FromArgb(255, 111, 112);

        return ToolingPalette.For(theme).Foreground;
    }
}
