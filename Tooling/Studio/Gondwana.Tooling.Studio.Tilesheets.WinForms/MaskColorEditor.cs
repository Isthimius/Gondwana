using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using MaskRgba = Gondwana.Tooling.Studio.Tilesheets.WinForms.PropertyFields.MaskRgba;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

/// <summary>Edits the RGB components of a GTS mask while preserving its stored alpha.</summary>
internal sealed class MaskColorEditor : UITypeEditor
{
    /// <inheritdoc/>
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    /// <inheritdoc/>
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider? provider, object? value)
    {
        using var dialog = new ColorDialog
        {
            Color = value is MaskRgba current ? Color.FromArgb(current.Red, current.Green, current.Blue) : Color.Black,
            FullOpen = true
        };

        return dialog.ShowDialog() == DialogResult.OK
            ? new MaskRgba(
                dialog.Color.R,
                dialog.Color.G,
                dialog.Color.B,
                value is MaskRgba original ? original.Alpha : (byte)255)
            : value;
    }

    /// <inheritdoc/>
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;

    /// <inheritdoc/>
    public override void PaintValue(PaintValueEventArgs e)
    {
        if (e.Value is not MaskRgba color)
            return;

        if (e.Context?.GetService(typeof(IWindowsFormsEditorService)) is Control table &&
            table.Parent is MaskColorPropertyGrid grid)
        {
            using var transform = e.Graphics.Transform;
            PointF[] origin = [PointF.Empty];
            transform.TransformPoints(origin);
            grid.ObserveColorValueOrigin(table, origin[0]);
        }

        using var brush = new SolidBrush(Color.FromArgb(color.Red, color.Green, color.Blue));

        e.Graphics.FillRectangle(brush, e.Bounds);

        e.Graphics.DrawRectangle(
            Pens.Black,
            e.Bounds.Left,
            e.Bounds.Top,
            Math.Max(0, e.Bounds.Width - 1),
            Math.Max(0, e.Bounds.Height - 1));
    }
}
