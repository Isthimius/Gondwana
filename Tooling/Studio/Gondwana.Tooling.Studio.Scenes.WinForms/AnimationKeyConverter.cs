using System.ComponentModel;
using System.Globalization;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed class AnimationKeyConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) => new(
        new string?[] { null }.Concat(
            (context?.Instance switch
            {
                TilePropertyAdapter tile => tile.AnimationKeys,
                BulkTilePropertiesDialog.Values values => values.AnimationKeys,
                _ => Enumerable.Empty<string>()
            })
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)).ToArray());

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text && (string.IsNullOrWhiteSpace(text) || text == "(none)")
            ? null
            : base.ConvertFrom(context, culture, value);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        destinationType == typeof(string) && value is null
            ? "(none)"
            : base.ConvertTo(context, culture, value, destinationType);
}
