using System.ComponentModel;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

/// <summary>Guards the CSS-style presentation order for sprite collision insets.</summary>
public sealed class CssEdgeOrderTests
{
    [Fact]
    public void CollisionAdjustmentPropertiesAreDeclaredClockwise()
    {
        var order = TypeDescriptor.GetProperties(typeof(CollisionInsetsEditor.Edges)).Cast<PropertyDescriptor>()
            .Select(property => property.Name);

        Assert.Equal(new[] { "Top", "Right", "Bottom", "Left" }, order);
    }
}
