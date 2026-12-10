using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

internal sealed partial class SpriteProperties : IThumbnailPropertySource
{
    internal ISpriteVisualPropertySource? Visuals { get; set; }

    bool IThumbnailPropertySource.ThumbnailContextIsCurrent => Visuals?.IsCurrent(this) == true;

    ThumbnailChoices IThumbnailPropertySource.GetThumbnailChoices(string propertyName, object? current) => propertyName switch
    {
        nameof(Frame) => Visuals!.Frames(current as SpriteFrameDefinition),
        nameof(AnimationKey) => Visuals!.Animations(current as string),
        _ => throw new ArgumentOutOfRangeException(nameof(propertyName))
    };

    FramePreview? IThumbnailPropertySource.GetThumbnailPreview(string propertyName, object? value) => propertyName switch
    {
        nameof(Frame) => Visuals?.FramePreview(value as SpriteFrameDefinition),
        nameof(AnimationKey) => Visuals?.AnimationPreview(value as string),
        _ => null
    };

    partial void ConfigureVisualProperty(ref PropertyDescriptor property)
    {
        if (property.Name is nameof(Frame) or nameof(AnimationKey))
            property = TypeDescriptor.CreateProperty(typeof(SpriteProperties), property,
                new EditorAttribute(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor)));
    }

    partial void FrameAssigned() => Visuals?.FrameAssigned(this);
    partial void AnimationAssigned() => Visuals?.AnimationAssigned(this);
}
