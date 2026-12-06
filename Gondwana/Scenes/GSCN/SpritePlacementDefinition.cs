using System.Drawing;
using Gondwana.Drawing.Sprites.GSPR;

namespace Gondwana.Scenes.GSCN;

/// <summary>An authored sprite on the enclosing layer. Supply a template key or an inline configuration.</summary>
public sealed class SpritePlacementDefinition
{
    /// <summary>Optional runtime identity. An empty ID requests a new GUID at materialization.</summary>
    public Guid Id { get; set; }

    /// <summary>Optional runtime lookup name.</summary>
    public string? Nickname { get; set; }

    /// <summary>Initial fractional grid coordinates on the enclosing layer.</summary>
    public PointF Position { get; set; }

    /// <summary>Logical key of a registered template.</summary>
    public string? TemplateKey { get; set; }

    /// <summary>Complete inline initial configuration for a sprite without a template.</summary>
    public SpriteConfigurationDefinition? Configuration { get; set; }

    /// <summary>Explicit changes to the referenced template's initial values.</summary>
    public SpriteOverrideDefinition? Overrides { get; set; }
}
