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
        var rows = new List<(ToolStripControlHost Host, OverlayLegendRow Row)>();
        bool updatingLayout = false;

        foreach (var (kind, label, applicable) in options)
        {
            var row = new OverlayLegendRow(
                kind, label, settings, enabled => changeVisibility(kind, enabled), ChooseColor,
                applicable && visible(kind))
            {
                Enabled = applicable
            };

            var host = new ToolStripControlHost(row)
            {
                AutoSize = false,
                Size = row.Size,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            rows.Add((host, row));
            menu.DropDownItems.Add(host);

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

        menu.DropDownOpening += (_, _) => RefreshLayout();
        menu.DropDown.FontChanged += (_, _) => RefreshLayout();
        menu.DropDown.DpiChangedAfterParent += (_, _) => RefreshLayout();
        RefreshLayout();
        return menu;

        void RefreshLayout()
        {
            if (updatingLayout || rows.Count == 0 || rows[0].Row.IsDisposed)
                return;

            updatingLayout = true;
            var dropdown = menu.DropDown;
            dropdown.SuspendLayout();

            try
            {
                int dpi = dropdown.IsHandleCreated ? dropdown.DeviceDpi : owner.DeviceDpi;
                var sizes = rows.Select(pair => pair.Row.MeasureLayout(dpi, dropdown.Font)).ToArray();
                int width = sizes.Max(size => size.Width);

                for (int index = 0; index < rows.Count; index++)
                    rows[index].Host.Size = new Size(width, sizes[index].Height);
            }
            finally
            {
                dropdown.ResumeLayout(performLayout: true);
                updatingLayout = false;
            }
        }
    }
}
