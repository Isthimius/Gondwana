using System.ComponentModel;
using System.Drawing.Design;
using System.Reflection;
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
                    new EditorAttribute(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor)))
                : property)
            .ToArray(), readOnly: true);

    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
}
