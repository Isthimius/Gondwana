using System.Drawing.Drawing2D;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

/// <summary>Workspace tab renderer. DockPanel Suite retains ownership of docking and document lifetimes.</summary>
internal sealed class DocumentTabStrip : DockPaneStripBase
{
    private readonly bool _fitPaneTitles;
    private readonly Font _documentFont = new(DocumentTabSizing.FontFamilyName, DocumentTabSizing.FontPoints, FontStyle.Regular, GraphicsUnit.Point);
    private readonly ToolTip _toolTip = new();
    private readonly ContextMenuStrip _windowList = new();
    private Rectangle[] _bounds = [];
    private Rectangle _listBounds;
    private int _firstVisible;
    private Point _mouse = new(-1, -1);
    private IDockContent? _pressedClose;
    private bool _pressedList;
    private bool _tabDrag;

    private const TextFormatFlags TabTextFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    internal DocumentTabStrip(DockPane pane, bool fitPaneTitles = false) : base(pane)
    {
        _fitPaneTitles = fitPaneTitles;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        ToolingAppearance.Apply(_toolTip);
        ToolingAppearance.Apply(_windowList);
        AccessibleName = "Workspace tabs";
    }

    private bool IsDocument => Appearance == DockPane.AppearanceStyle.Document;

    private Font TabFont => IsDocument && !_fitPaneTitles
        ? _documentFont
        : DockPane.DockPanel.Theme.Skin.DockPaneStripSkin.TextFont;

    private DocumentTabMetrics Metrics => DocumentTabSizing.ForDpi(DeviceDpi);

    protected override int MeasureHeight()
    {
        if (IsDocument)
        {
            if (_fitPaneTitles)
                return Math.Max(TabFont.Height, Metrics.FileIconSize) + ToolbarSizing.Pixels(6, DeviceDpi);

            return Metrics.TabHeight;
        }

        if (DockPane.IsAutoHide || Tabs.Count <= 1)
            return 0;

        // Keep the standard compact tool-window tab height rather than the larger document height.
        return Math.Max(TabFont.Height + (PatchController.EnableHighDpi == true ? 2 : 0), 20);
    }

    protected override void OnRefreshChanges()
    {
        base.OnRefreshChanges();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Parent?.PerformLayout();
        Invalidate();
    }

    private void Arrange(int preferredIndex = -1)
    {
        int height = MeasureHeight();
        var widths = new int[Tabs.Count];
        var metrics = Metrics;

        for (int i = 0; i < widths.Length; i++)
        {
            var handler = Tabs[i].Content.DockHandler;
            int text = TextRenderer.MeasureText(handler.TabText, TabFont, new Size(int.MaxValue, int.MaxValue), TabTextFlags).Width;

            if (IsDocument)
            {
                int icon = DockPane.DockPanel.ShowDocumentIcon ? metrics.FileIconSize + metrics.IconTextGap : 0;
                int close = metrics.CloseIconSize + metrics.HorizontalPadding;
                int preferred = text + metrics.HorizontalPadding * 2 + icon + close;
                widths[i] = _fitPaneTitles ? preferred : Math.Min(metrics.MaximumTabWidth, preferred);
            }
            else
                widths[i] = TextRenderer.MeasureText(handler.TabText, TabFont).Width + 5;
        }

        _listBounds = Rectangle.Empty;

        if (IsDocument)
        {
            int listWidth = Math.Min(ClientSize.Width, ToolbarSizing.Pixels(28, DeviceDpi));
            _listBounds = new Rectangle(Math.Max(0, ClientSize.Width - listWidth), 0, listWidth, height);
            int active = preferredIndex >= 0 ? preferredIndex : Tabs.IndexOf(DockPane.ActiveContent);
            _bounds = DocumentTabLayout.ArrangeDocuments(widths, Math.Max(0, ClientSize.Width - listWidth), height, active, ref _firstVisible);
        }
        else
            _bounds = DocumentTabLayout.ArrangeToolWindows(widths, ClientSize.Width, height);

        if (RightToLeft == RightToLeft.Yes)
        {
            for (int i = 0; i < _bounds.Length; i++)
            {
                if (!_bounds[i].IsEmpty)
                    _bounds[i] = Mirror(_bounds[i]);
            }

            if (!_listBounds.IsEmpty)
                _listBounds = Mirror(_listBounds);
        }
    }

    private Rectangle Mirror(Rectangle bounds) => new(ClientSize.Width - bounds.Right, bounds.Y, bounds.Width, bounds.Height);

    private Rectangle CloseBounds(int index)
    {
        var tab = _bounds[index];
        var metrics = Metrics;
        var handler = Tabs[index].Content.DockHandler;

        if (!IsDocument || tab.Width < metrics.CloseIconSize + metrics.HorizontalPadding * 2 ||
            !handler.CloseButtonVisible || !handler.CloseButton)
            return Rectangle.Empty;

        int x = RightToLeft == RightToLeft.Yes
            ? tab.Left + metrics.HorizontalPadding
            : tab.Right - metrics.HorizontalPadding - metrics.CloseIconSize;

        return new Rectangle(x, tab.Top + (tab.Height - metrics.CloseIconSize) / 2, metrics.CloseIconSize, metrics.CloseIconSize);
    }

    private bool ShowsClose(int index) =>
        IsDocument && (ReferenceEquals(Tabs[index].Content, DockPane.ActiveContent) || _bounds[index].Contains(_mouse));

    private bool CloseHit(int index, Point point)
    {
        if (index < 0 || index >= _bounds.Length || !ShowsClose(index))
            return false;

        var bounds = CloseBounds(index);

        if (bounds.IsEmpty)
            return false;

        bounds.Inflate(ToolbarSizing.Pixels(3, DeviceDpi), ToolbarSizing.Pixels(3, DeviceDpi));
        bounds.Intersect(_bounds[index]);
        return bounds.Contains(point);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Arrange();
        var palette = DockPane.DockPanel.Theme.ColorPalette;
        e.Graphics.Clear(palette.MainWindowActive.Background);

        for (int i = 0; i < _bounds.Length; i++)
        {
            if (!_bounds[i].IsEmpty)
                DrawTab(e.Graphics, i);
        }

        if (!_listBounds.IsEmpty)
        {
            var color = palette.TabUnselected.Text;

            if (_listBounds.Contains(_mouse))
            {
                using var brush = new SolidBrush(palette.TabUnselectedHovered.Background);
                e.Graphics.FillRectangle(brush, _listBounds);
                color = palette.TabUnselectedHovered.Text;
            }

            int half = ToolbarSizing.Pixels(4, DeviceDpi);
            int x = _listBounds.Left + _listBounds.Width / 2;
            int y = _listBounds.Top + _listBounds.Height / 2;
            using var pen = new Pen(color, Math.Max(1, ToolbarSizing.Pixels(1, DeviceDpi)));
            int rise = ToolbarSizing.Pixels(2, DeviceDpi);
            e.Graphics.DrawLines(pen, new Point[] { new(x - half, y - rise), new(x, y + rise), new(x + half, y - rise) });
        }
    }

    private void DrawTab(Graphics graphics, int index)
    {
        var bounds = _bounds[index];
        var content = Tabs[index].Content;
        bool active = ReferenceEquals(content, DockPane.ActiveContent);
        bool hover = bounds.Contains(_mouse);
        var palette = DockPane.DockPanel.Theme.ColorPalette;
        Color background = palette.MainWindowActive.Background;
        Color foreground;

        if (IsDocument)
        {
            if (active)
            {
                var selected = DockPane.IsActiveDocumentPane ? palette.TabSelectedActive : palette.TabSelectedInactive;
                background = selected.Background;
                foreground = selected.Text;
            }
            else if (hover)
            {
                background = palette.TabUnselectedHovered.Background;
                foreground = palette.TabUnselectedHovered.Text;
            }
            else
                foreground = palette.TabUnselected.Text;
        }
        else if (active)
        {
            var selected = DockPane.IsActiveDocumentPane ? palette.ToolWindowTabSelectedActive : palette.ToolWindowTabSelectedInactive;
            background = selected.Background;
            foreground = selected.Text;
        }
        else if (hover)
        {
            background = palette.ToolWindowTabUnselectedHovered.Background;
            foreground = palette.ToolWindowTabUnselectedHovered.Text;
        }
        else
            foreground = palette.ToolWindowTabUnselected.Text;

        var state = graphics.Save();

        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            using var backgroundBrush = new SolidBrush(background);
            graphics.FillRectangle(backgroundBrush, bounds);

            if (!IsDocument)
            {
                var textBounds = Rectangle.FromLTRB(bounds.Left + 2, bounds.Top, Math.Max(bounds.Left + 2, bounds.Right - 3), bounds.Bottom);
                var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis;

                if (RightToLeft == RightToLeft.Yes)
                    flags |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;

                TextRenderer.DrawText(graphics, content.DockHandler.TabText, TabFont, textBounds, foreground, flags);
                using var border = new Pen(palette.ToolWindowBorder);
                graphics.DrawLine(border, bounds.Left, bounds.Top, bounds.Right - 1, bounds.Top);

                if (active)
                    graphics.DrawRectangle(border, bounds.Left, bounds.Top, bounds.Width - 1, bounds.Height - 1);

                return;
            }

            DrawDocumentContents(graphics, index, foreground);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private void DrawDocumentContents(Graphics graphics, int index, Color foreground)
    {
        var tab = _bounds[index];
        var metrics = Metrics;
        var content = Tabs[index].Content;
        bool rtl = RightToLeft == RightToLeft.Yes;
        int left = tab.Left + metrics.HorizontalPadding;
        int right = tab.Right - metrics.HorizontalPadding;
        var close = CloseBounds(index);

        if (!close.IsEmpty)
        {
            if (rtl)
                left = close.Right + metrics.HorizontalPadding;
            else
                right = close.Left - metrics.HorizontalPadding;
        }

        if (DockPane.DockPanel.ShowDocumentIcon && content.DockHandler.Icon is { } icon)
        {
            int iconX = rtl ? right - metrics.FileIconSize : left;
            var iconBounds = new Rectangle(iconX, tab.Top + (tab.Height - metrics.FileIconSize) / 2,
                metrics.FileIconSize, metrics.FileIconSize);

            if (tab.Contains(iconBounds))
                graphics.DrawIcon(icon, iconBounds);

            if (rtl)
                right -= metrics.FileIconSize + metrics.IconTextGap;
            else
                left += metrics.FileIconSize + metrics.IconTextGap;
        }

        if (right > left)
        {
            var textBounds = Rectangle.FromLTRB(left, tab.Top, right, tab.Bottom);
            var flags = rtl ? TabTextFlags | TextFormatFlags.RightToLeft | TextFormatFlags.Right : TabTextFlags;
            TextRenderer.DrawText(graphics, content.DockHandler.TabText, TabFont, textBounds, foreground, flags);
        }

        if (!close.IsEmpty && ShowsClose(index))
        {
            using var pen = new Pen(foreground, Math.Max(1, ToolbarSizing.Pixels(1, DeviceDpi)));
            int inset = Math.Max(1, ToolbarSizing.Pixels(2, DeviceDpi));
            graphics.DrawLine(pen, close.Left + inset, close.Top + inset, close.Right - inset - 1, close.Bottom - inset - 1);
            graphics.DrawLine(pen, close.Right - inset - 1, close.Top + inset, close.Left + inset, close.Bottom - inset - 1);
        }
    }

    protected override void EnsureTabVisible(IDockContent content)
    {
        int index = Tabs.IndexOf(content);

        if (IsDocument && index >= 0)
            Arrange(index);

        Invalidate();
    }

    protected override int HitTest(Point point)
    {
        Arrange();

        for (int i = 0; i < _bounds.Length; i++)
        {
            if (_bounds[i].Contains(point))
                return i;
        }

        return -1;
    }

    protected override Rectangle GetTabBounds(Tab tab)
    {
        Arrange();
        int index = Tabs.IndexOf(tab);
        return index >= 0 && index < _bounds.Length ? _bounds[index] : Rectangle.Empty;
    }

    public override GraphicsPath GetOutline(int index)
    {
        Arrange();
        var path = new GraphicsPath();
        var pane = DockPane.RectangleToScreen(DockPane.ClientRectangle);

        if (index < 0 || index >= _bounds.Length || _bounds[index].IsEmpty)
        {
            if (pane.Width > 0 && pane.Height > 0)
                path.AddRectangle(pane);

            return path;
        }

        var tab = RectangleToScreen(_bounds[index]);
        bool bottom = !IsDocument || DockPane.DockPanel.DocumentTabStripLocation == DocumentTabStripLocation.Bottom;

        if (bottom)
        {
            path.AddPolygon(new Point[]
            {
                new Point(pane.Left, pane.Top), new Point(pane.Right, pane.Top),
                new Point(pane.Right, tab.Top), new Point(tab.Right, tab.Top),
                new Point(tab.Right, tab.Bottom), new Point(tab.Left, tab.Bottom),
                new Point(tab.Left, tab.Top), new Point(pane.Left, tab.Top)
            });
        }
        else
        {
            path.AddPolygon(new Point[]
            {
                new Point(tab.Left, tab.Top), new Point(tab.Right, tab.Top),
                new Point(tab.Right, tab.Bottom), new Point(pane.Right, tab.Bottom),
                new Point(pane.Right, pane.Bottom), new Point(pane.Left, pane.Bottom),
                new Point(pane.Left, tab.Bottom), new Point(tab.Left, tab.Bottom)
            });
        }

        return path;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _mouse = e.Location;
        int index = HitTest(e.Location);
        _tabDrag = e.Button == MouseButtons.Left && index >= 0;

        if (e.Button == MouseButtons.Left && _listBounds.Contains(e.Location))
        {
            _pressedList = true;
            _tabDrag = false;
            Capture = true;
            return;
        }

        if (e.Button == MouseButtons.Left && CloseHit(index, e.Location))
        {
            _pressedClose = Tabs[index].Content;
            _tabDrag = false;
            Capture = true;
            return;
        }

        base.OnMouseDown(e);
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        const int leftButtonDoubleClick = 0x0203;

        if (m.Msg == leftButtonDoubleClick)
        {
            long coordinates = m.LParam.ToInt64();
            var point = new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16)));
            int index = HitTest(point);
            _mouse = point;

            // Do not pass chrome double-clicks to the base class's float/redock handler.
            if (_listBounds.Contains(point) || CloseHit(index, point))
                return;
        }

        base.WndProc(ref m);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _mouse = e.Location;

        if (e.Button != MouseButtons.Left || _tabDrag)
            base.OnMouseMove(e);

        int index = HitTest(e.Location);
        string tip = string.Empty;

        if (_listBounds.Contains(e.Location))
            tip = "Open documents";
        else if (index >= 0)
        {
            var handler = Tabs[index].Content.DockHandler;
            tip = CloseHit(index, e.Location) ? "Close" : handler.ToolTipText ?? handler.TabText;
        }

        if (_toolTip.GetToolTip(this) != tip)
            _toolTip.SetToolTip(this, tip);

        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var close = _pressedClose;
        bool list = _pressedList;
        _pressedClose = null;
        _pressedList = false;
        _tabDrag = false;

        if (close is not null || list)
        {
            Capture = false;
            int index = HitTest(e.Location);

            if (e.Button == MouseButtons.Left)
            {
                if (list && _listBounds.Contains(e.Location))
                    ShowWindowList();
                else if (close is not null && index >= 0 && ReferenceEquals(Tabs[index].Content, close) && CloseHit(index, e.Location))
                    TryCloseTab(index);
            }

            if (!IsDisposed)
                Invalidate();

            return;
        }

        base.OnMouseUp(e);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);

        if (!Capture)
        {
            _pressedClose = null;
            _pressedList = false;
            _tabDrag = false;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = new Point(-1, -1);
        _toolTip.SetToolTip(this, string.Empty);
        Invalidate();
    }

    private void ShowWindowList()
    {
        while (_windowList.Items.Count > 0)
        {
            var item = _windowList.Items[0];
            _windowList.Items.RemoveAt(0);
            item.Dispose();
        }

        foreach (var tab in Tabs)
        {
            var content = tab.Content;
            var item = new ToolStripMenuItem(content.DockHandler.TabText.Replace("&", "&&", StringComparison.Ordinal))
            {
                Checked = ReferenceEquals(content, DockPane.ActiveContent)
            };

            item.Click += (_, _) =>
            {
                if (Tabs.Contains(content))
                    content.DockHandler.Activate();
            };

            _windowList.Items.Add(item);
        }

        if (_windowList.Items.Count > 0)
            _windowList.Show(this, new Point(_listBounds.Left, _listBounds.Bottom));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _windowList.Dispose();
            _documentFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
