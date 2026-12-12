using System.Collections;
using System.ComponentModel;
using System.Globalization;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Inline signed numeric input. Empty text lets the owning property restore its default.</summary>
internal class PlacementNumberConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text)
            return base.ConvertFrom(context, culture, value);

        return string.IsNullOrWhiteSpace(text) ? null : Parse(text, culture ?? CultureInfo.CurrentCulture);
    }

    protected virtual object Parse(string text, CultureInfo culture) =>
        int.Parse(text, NumberStyles.Integer, culture);

    protected virtual bool Allows(char character, NumberFormatInfo format) =>
        char.IsAsciiDigit(character) || format.NegativeSign.Contains(character) || format.PositiveSign.Contains(character);

    // PropertyGrid reuses its inline TextBox for many rows. Filter only our numeric
    // fields. ConvertFrom also validates the entire value on paste and commit.
    internal static void FilterInput(PropertyGrid grid)
    {
        Attach(grid);

        void Attach(Control control)
        {
            if (control is TextBox box)
                box.KeyPress += (_, e) =>
                {
                    if (!char.IsControl(e.KeyChar) && grid.SelectedGridItem?.PropertyDescriptor?.Converter is PlacementNumberConverter number)
                        e.Handled = !number.Allows(e.KeyChar, CultureInfo.CurrentCulture.NumberFormat);
                };

            control.ControlAdded += (_, e) =>
            {
                if (e.Control is { } child)
                    Attach(child);
            };
            foreach (Control child in control.Controls)
                Attach(child);
        }
    }
}

internal sealed class PlacementRotationConverter : PlacementNumberConverter
{
    // The engine stores degrees as a float. Preserve existing fractional values
    // when displaying them, and accept only whole degrees for new edits.
    protected override object Parse(string text, CultureInfo culture) =>
        float.TryParse(text, NumberStyles.Integer, culture, out float degrees) && float.IsFinite(degrees)
            ? degrees
            : throw new FormatException("Enter a whole number of degrees.");
}

internal sealed class PlacementCoordinateConverter : PlacementNumberConverter
{
    protected override object Parse(string text, CultureInfo culture) =>
        float.TryParse(text, NumberStyles.Float, culture, out float coordinate) && float.IsFinite(coordinate)
            ? coordinate
            : throw new FormatException("Enter a finite grid coordinate.");

    protected override bool Allows(char character, NumberFormatInfo format) =>
        base.Allows(character, format) || format.NumberDecimalSeparator.Contains(character) || character is 'e' or 'E';
}

internal sealed class PlacementPositionConverter : ExpandableObjectConverter
{
    public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

    public override object CreateInstance(ITypeDescriptorContext? context, IDictionary values) =>
        new PointF((float?)values[nameof(PointF.X)] ?? 0, (float?)values[nameof(PointF.Y)] ?? 0);

    public override PropertyDescriptorCollection GetProperties(
        ITypeDescriptorContext? context, object value, Attribute[]? attributes)
    {
        var fields = TypeDescriptor.GetProperties(typeof(PointF));
        return new(new[] { nameof(PointF.X), nameof(PointF.Y) }.Select(axis =>
            TypeDescriptor.CreateProperty(typeof(PointF), fields[axis]!,
                new TypeConverterAttribute(typeof(PlacementCoordinateConverter)),
                new DescriptionAttribute(axis == nameof(PointF.X)
                    ? "Horizontal position in layer grid cells, including fractional cells."
                    : "Vertical position in layer grid cells, including fractional cells."),
                NotifyParentPropertyAttribute.Yes)).ToArray(), readOnly: true);
    }
}
