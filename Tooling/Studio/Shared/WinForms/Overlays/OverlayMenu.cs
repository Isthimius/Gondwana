namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>The common overlay legend, visibility toggles and persisted color picker.</summary>
internal static class OverlayMenu
{
    internal static ToolStripDropDownButton Create(
        Control owner,
        OverlaySettings settings,
        IEnumerable<(OverlayKind Kind, string Label, bool Applicable)> options,
        Func<OverlayKind, bool> visible,
        Action<OverlayKind, bool> changeVisibility)
    {
        var menu = new ToolStripDropDownButton("Overlays")
        {
            Name = "Overlays",
            DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            ToolTipText = "Overlays / legend",
            AccessibleName = "Overlays / legend",
            AutoToolTip = false
        };

        foreach (var (kind, label, applicable) in options)
        {
            var row = new OverlayLegendRow(
                kind, label, settings, enabled => changeVisibility(kind, enabled), ChooseColor,
                applicable && visible(kind))
            {
                Enabled = applicable
            };

            menu.DropDownItems.Add(new ToolStripControlHost(row)
            {
                AutoSize = false,
                Size = row.Size,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            });

            void ChooseColor()
            {
                menu.HideDropDown();
                using var dialog = new ColorDialog { Color = settings[kind], FullOpen = true };

                if (dialog.ShowDialog(owner) != DialogResult.OK)
                    return;

                try
                {
                    settings.SetColor(kind, dialog.Color);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ThemedMessageBox.Show(owner,
                        $"Could not save overlay colors to {settings.FilePath}.\n{ex.Message}",
                        "Overlay settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        return menu;
    }
}
