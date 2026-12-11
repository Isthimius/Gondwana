using System.Drawing;

namespace Gondwana.Scenes.GSCN;

/// <summary>An authored sprite on the enclosing layer, referencing a template and optional explicit overrides.</summary>
public sealed class SpritePlacementDefinition
{
    /// <summary>Optional runtime identity. An empty ID requests a new GUID at materialization.</summary>
    public Guid Id { get; set; }

    /// <summary>Optional runtime lookup name.</summary>
    public string? Nickname { get; set; }

    /// <summary>Initial fractional grid coordinates on the enclosing layer.</summary>
    public PointF Position { get; set; }

    /// <summary>Required nonblank logical key of a registered template.</summary>
    public string? TemplateKey { get; set; }

    /// <summary>Explicit changes to the referenced template's initial values.</summary>
    public SpriteOverrideDefinition? Overrides { get; set; }
}
