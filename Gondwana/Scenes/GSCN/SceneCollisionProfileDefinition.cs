using System.ComponentModel;

namespace Gondwana.Scenes.GSCN;

/// <summary>
/// Defines one named scene collision profile using group names rather than runtime masks.
/// </summary>
public sealed class SceneCollisionProfileDefinition
{
    /// <summary>
    /// Gets or sets the profile name.
    /// </summary>
    [Category("Identity")]
    [Description("Name used to assign this profile to a layer, tile, or sprite.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the collision group assigned to the profile.
    /// </summary>
    [Category("Collision")]
    [Description("Group that tiles and sprites using this profile belong to.")]
    public string CollisionGroup { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets collision groups with which this profile interacts.
    /// </summary>
    [Category("Collision")]
    [Description("Groups this profile checks for collisions when CollidesWithAll is off.")]
    public List<string> CollidesWith { get; set; } = [];

    /// <summary>
    /// Gets or sets whether this profile interacts with all collision groups.
    /// </summary>
    [Category("Collision")]
    [Description("Check every group for collisions, including groups added later.")]
    public bool CollidesWithAll { get; set; }
}
