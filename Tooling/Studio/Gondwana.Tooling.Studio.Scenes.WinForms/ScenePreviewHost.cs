using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// Keeps status in a sibling window so native canvas scrolling cannot move its pixels.
/// </summary>
internal sealed class ScenePreviewHost : Panel
{
    private readonly ScenePreviewControl _preview;
    private readonly StatusOverlay _status = new();

    internal ScenePreviewHost(ScenePreviewControl preview)
    {
        _preview = preview;
        Dock = DockStyle.Fill;
        Controls.AddRange([_status, preview]);
        _preview.Invalidated += PreviewInvalidated;
        _preview.FontChanged += PreviewLayoutChanged;
        _preview.SizeChanged += PreviewLayoutChanged;
        _preview.LocationChanged += PreviewLayoutChanged;
        _preview.HandleCreated += PreviewLayoutChanged;
        _preview.VisibleChanged += PreviewLayoutChanged;
        UpdateStatus();
    }

    private void PreviewInvalidated(object? sender, InvalidateEventArgs e) => UpdateStatus();

    private void PreviewLayoutChanged(object? sender, EventArgs e) => UpdateStatus();

    private void UpdateStatus()
    {
        _status.Font = _preview.Font;
        _status.Text = _preview.StatusText;

        var size = _status.GetPreferredSize(Size.Empty);
        var bounds = _preview.ClientRectangle;
        bounds.Offset(_preview.Location);
        bounds.Inflate(-4, -4);

        int width = Math.Max(0, Math.Min(size.Width, bounds.Width));
        int height = Math.Max(0, Math.Min(size.Height, bounds.Height));
        _status.Bounds = new Rectangle(
            bounds.Left + (bounds.Width - width) / 2,
            bounds.Bottom - height,
            width,
            height);

        _status.Visible = _preview.Visible && _status.Text.Length > 0 && _status.Width > 0 && _status.Height > 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _preview.Invalidated -= PreviewInvalidated;
            _preview.FontChanged -= PreviewLayoutChanged;
            _preview.SizeChanged -= PreviewLayoutChanged;
            _preview.LocationChanged -= PreviewLayoutChanged;
            _preview.HandleCreated -= PreviewLayoutChanged;
            _preview.VisibleChanged -= PreviewLayoutChanged;
        }

        base.Dispose(disposing);
    }

    private sealed class StatusOverlay : Control
    {
        private Size? _preferredSize;

        internal StatusOverlay()
        {
            ToolingAppearance.PreserveColors(this);
            BackColor = Color.White;
            ForeColor = Color.Black;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (_preferredSize is { } cached)
                return cached;

            using var graphics = CreateGraphics();
            var size = Size.Ceiling(graphics.MeasureString(Text, Font));
            _preferredSize = new Size(size.Width + 8, size.Height + 8);
            return _preferredSize.Value;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            _preferredSize = null;
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            _preferredSize = null;
            base.OnFontChanged(e);
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            _preferredSize = null;
            base.OnDpiChangedAfterParent(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            e.Graphics.DrawString(
                Text,
                Font,
                Brushes.Black,
                new PointF(4, 4));
        }

        protected override void WndProc(ref Message m)
        {
            const int NonClientHitTest = 0x0084;
            const int TransparentHit = -1;

            if (m.Msg == NonClientHitTest)
            {
                // Preserve canvas selection, drag/drop, and wheel input under the overlay.
                m.Result = TransparentHit;
                return;
            }

            base.WndProc(ref m);
        }
    }
}
