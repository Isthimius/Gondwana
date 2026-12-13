using System.ComponentModel;
using System.Drawing.Design;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

// The other partial is source-linked into portable model tests. Keep the
// property editor and its preview ownership entirely within the Windows host.
internal sealed partial class AnimationPropertyAdapter : CustomTypeDescriptor, IThumbnailPropertySource
{
    internal AnimationNextCyclePropertySource? Visuals { get; set; }

    bool IThumbnailPropertySource.ThumbnailContextIsCurrent => Visuals?.IsCurrent == true;

    ThumbnailChoices IThumbnailPropertySource.GetThumbnailChoices(string propertyName, object? current) =>
        propertyName == nameof(NextCycleKey)
            ? Visuals!.Choices(current as string)
            : throw new ArgumentOutOfRangeException(nameof(propertyName));

    FramePreview? IThumbnailPropertySource.GetThumbnailPreview(string propertyName, object? value) =>
        propertyName == nameof(NextCycleKey) ? Visuals?.Preview(value as string) : null;

    public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => new(
        TypeDescriptor.GetProperties(this, attributes, noCustomTypeDesc: true)
            .Cast<PropertyDescriptor>()
            .Where(property => typeof(AnimationPropertyAdapter).GetProperty(
                property.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly) is not null)
            .Select(property => property.Name == nameof(NextCycleKey)
                ? TypeDescriptor.CreateProperty(typeof(AnimationPropertyAdapter), property,
                    new EditorAttribute(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor)),
                    new TypeConverterAttribute(typeof(NextCycleKeyDisplayConverter)))
                : property)
            .ToArray(), readOnly: true);

    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
}

/// <summary>Shows the blank next-cycle key as (self) without conflating it with a literal key named "(self)".</summary>
internal sealed class NextCycleKeyDisplayConverter : StringConverter
{
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture,
        object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is string key)
            return key.Length == 0 ? "(self)"
                : key == "(self)" || key.StartsWith('"') ? JsonSerializer.Serialize(key) : key;

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
            return text == "(self)" ? string.Empty
                : text.StartsWith('"') ? JsonSerializer.Deserialize<string>(text) ?? string.Empty : text;

        return base.ConvertFrom(context, culture, value);
    }
}
