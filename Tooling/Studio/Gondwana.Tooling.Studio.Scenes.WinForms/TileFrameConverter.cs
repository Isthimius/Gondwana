using System.ComponentModel;
using System.Globalization;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed class TileFrameConverter : TypeConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        destinationType == typeof(string)
            ? TileVisualChoices.FrameText(value as SceneFrameDefinition)
            : base.ConvertTo(context, culture, value, destinationType);
}
