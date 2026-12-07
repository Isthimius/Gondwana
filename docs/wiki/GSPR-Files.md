# GSPR sprite templates

A GSPR document defines one or more reusable sprite templates. Each member has a unique logical `Key`. The sprite manager compares keys without regard to case. A template has no scene, layer, position or instance ID.

```json
{
  "Definitions": [
    { "Key": "Goblin", "Visible": true, "RenderSize": "32, 48" },
    { "Key": "Pickup", "Visible": true, "EnableFog": true }
  ]
}
```

The configuration fields correspond to [[SpriteTemplate]]. An omitted frame leaves the artwork unassigned. An empty render size uses the normal sizing policy of the destination layer and frame. Visibility defaults to false. Nullable collision fields preserve frame-derived settings, and the destination scene resolves the collision profile during instantiation.

## Loading, capturing and saving

```csharp
var serializers = Engine.Instance.Serializers;
var definitions = serializers.Sprites.LoadAll("actors.gspr");
var templates = serializers.Sprites.LoadAllTemplates("actors.gspr");
var guard = SpriteManager.Instance.CreateSprite(templates[0], layer, new Vector2(5, 10), "guard");
serializers.Sprites.SaveAll("updated.gspr", templates);
```

Use `LoadTemplate(path, key)` for a selected member or `ToTemplate(definition)` for an existing DTO. These APIs register the result with `SpriteManager`. A duplicate registration fails. A failed batch removes the registrations made by that batch. `FromTemplate` and `FromTemplates` capture reusable configuration. Authored documents support `LoadDocument`, `SaveDocument`, `ToDocumentJson`, and `FromDocumentJson`. Loose files, readable streams, and typed GAF entries support logical member selection.

Load artwork and animation cycles before materializing the templates that refer to them. Templates can be registered before creating any scene. Optional `TilesheetSources` and `AnimationSources` identify loose or packed documents for authoring tools. Runtime validation checks the logical configuration. Authoring validation also checks source metadata. Capture accepts `includeAuthoringReferences`, and materialization accepts `trackProvenance`. Each loaded template tracks its own member identity and source fidelity.

## Placing a template

The GSPR editor's **Tilesheets** pane accepts loose and packed GTS drops from the Working Directory as source imports, without assigning a frame. Select the template in the GSPR editor. Drag it onto a layer in the GSCN scene preview, or use the scene editor’s **Placements** menu. Each placement belongs to that scene layer. The scene stores its own overrides, coordinates, and optional ID and nickname. See [[GSCN Files|GSCN-Files#visual-sprite-placement]].

The placed-sprite GSPR format and its live-sprite serializer APIs were removed in this breaking change. Author reusable definitions in GSPR and compose scenes in GSCN.
