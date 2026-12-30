using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;

namespace Gondwana.Scenes.GSCN;

public sealed partial class SceneDefinitionSerializer
{
    private static void MaterializePlacement(SceneLayer layer, SpritePlacementDefinition placement)
    {
        var manager = SpriteManager.Instance;
        var key = placement.TemplateKey!;
        var origin = manager.GetTemplate(key)
                     ?? throw new InvalidDataException($"GSCN layer '{layer.ID}' references unregistered sprite template '{key}'.");
        var defaults = SpriteDefinitionSerializer.Instance.FromTemplate(origin, includeAuthoringReferences: false);
        var settings = placement.Overrides?.Apply(defaults) ?? defaults;
        var frame = placement.Overrides?.FrameSpecified == true ? settings.Frame?.Resolve() ?? default : origin.Frame;
        var errors = new List<string>();
        SpriteDefinitionValidator.ValidateConfiguration(settings, $"Layer '{layer.ID}' sprite '{placement.Nickname ?? placement.TemplateKey}'", errors);

        if (errors.Count != 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        if (settings.AnimationKey is { } animation)
        {
            if (!AnimationManager.Instance.TryGetRegisteredCycle(animation, out var cycle))
                throw new InvalidDataException($"Sprite on GSCN layer '{layer.ID}' references missing animation '{animation}'.");

            if (settings.StartAnimation && cycle.Sequence.FrameCount == 0)
                throw new InvalidDataException($"Sprite on GSCN layer '{layer.ID}' cannot start empty animation '{animation}'.");
        }

        var profile = string.IsNullOrWhiteSpace(settings.CollisionProfileName) ? manager.DefaultCollisionProfile : settings.CollisionProfileName;

        if (!layer.Scene!.CollisionProfiles.TryGet(profile, out _))
            throw new InvalidDataException($"Sprite on GSCN layer '{layer.ID}' references missing collision profile '{profile}'.");

        // A template can be used in several scenes. Check its effective name only
        // after applying this placement's overrides, including an explicit clear.
        CheckNavigationProfile(layer, placement.Nickname ?? key, settings.NavigationProfileName);

        manager.CreateConfiguredSprite(
            settings,
            frame,
            origin,
            layer,
            new Vector2(placement.Position.X, placement.Position.Y),
            placement.Nickname,
            placement.Id,
            isPlacement: true);
    }

    private static void CheckNavigationProfile(SceneLayer layer, string sprite, string? profileName)
    {
        if (!string.IsNullOrWhiteSpace(profileName) && !layer.Scene!.NavigationProfiles.TryGet(profileName, out _))
        {
            throw new InvalidDataException(
                $"Sprite '{sprite}' on GSCN layer '{layer.ID}' references missing navigation profile '{profileName}'.");
        }
    }

    private static SpritePlacementDefinition CapturePlacement(Sprite sprite)
    {
        if (sprite.Template is not { } template)
            throw new InvalidDataException(
                $"Sprite '{sprite.Nickname ?? sprite.Id.ToString()}' on layer '{sprite.SceneLayer.ID}' cannot be saved in GSCN without an originating sprite template.");

        if (!SpriteManager.Instance.ContainsTemplate(template))
            throw new InvalidDataException(
                $"Sprite '{sprite.Nickname ?? sprite.Id.ToString()}' on layer '{sprite.SceneLayer.ID}' cannot be saved in GSCN because its originating template '{template.Key}' is no longer the registered instance.");

        // A live sprite can arrive with a layer transferred from another scene.
        // Refuse to save an assignment the destination scene cannot restore.
        CheckNavigationProfile(sprite.SceneLayer, sprite.Nickname ?? template.Key, sprite.NavigationProfileName);

        var placement = new SpritePlacementDefinition
        {
            Id = sprite.Id,
            Nickname = sprite.Nickname,
            Position = sprite.SceneLayerCoordinates,
            TemplateKey = template.Key
        };

        var binding = sprite.StateMachine;
        if (binding is not null && !ReferenceEquals(AnimationManager.Instance.FindStateMachine(binding.Definition.Key), binding.Definition))
            throw new InvalidDataException($"Sprite '{sprite.Id}' is bound to a state machine '{binding.Definition.Key}' that is no longer registered.");

        var actual = new SpriteConfigurationDefinition
        {
            Frame = SpriteFrameDefinition.Capture(binding?.BindingFrame ?? sprite.CurrentFrame),
            RenderSize = sprite.RenderSize,
            Visible = sprite.Visible,
            ZOrder = sprite.ZOrder,
            Rotation = sprite.Rotation,
            HorizAlign = sprite.HorizAlign,
            VertAlign = sprite.VertAlign,
            NudgeX = sprite.NudgeX,
            NudgeY = sprite.NudgeY,
            EnableFog = sprite.EnableFog,
            AnimationKey = binding is null ? sprite.TileAnimator.CurrentCycle?.CycleKey : null,
            AnimationStateMachineKey = binding?.Definition.Key,
            CurrentState = sprite.CurrentState,
            ValidStates = binding is null ? [.. sprite.ValidStates] : [],
            StartAnimation = binding?.StartOnBind ?? sprite.TileAnimator.IsCycling,
            CollisionProfileName = sprite.CollisionProfileName,
            NavigationProfileName = sprite.NavigationProfileName,
            AdjustCollisionArea = sprite.AdjustCollisionArea,
            AdjustCollisionAreaByFrame = sprite.AdjustCollisionAreaByFrame,
            CollisionType = sprite.CollisionType,
            CollisionTypeByFrame = sprite.CollisionTypeByFrame,
            CollisionsEnabled = sprite.CollisionsEnabled
        };

        var defaults = SpriteDefinitionSerializer.Instance.FromTemplate(template, includeAuthoringReferences: false);
        NormalizeDefaults(defaults, sprite);
        placement.Overrides = CaptureOverrides(actual, defaults);
        return placement;
    }

    // Compare against the values that ordinary creation would produce on this layer.
    // If artwork changed, the captured Frame override also changes the derived size and collision defaults.
    private static void NormalizeDefaults(SpriteConfigurationDefinition defaults, Sprite sprite)
    {
        var frame = sprite.StateMachine?.BindingFrame ?? sprite.CurrentFrame;

        if (defaults.RenderSize.IsEmpty)
        {
            defaults.RenderSize = SpriteManager.Instance.SizeNewSpritesToSceneLayer
                ? new Size(sprite.SceneLayer.TileWidth, sprite.SceneLayer.TileHeight)
                : frame.TileSize;
        }

        defaults.ZOrder = Math.Max(1, defaults.ZOrder);
        defaults.Rotation %= 360f;

        if (defaults.Rotation < 0)
            defaults.Rotation += 360f;

        if (string.IsNullOrWhiteSpace(defaults.CollisionProfileName))
            defaults.CollisionProfileName = SpriteManager.Instance.DefaultCollisionProfile;

        if (string.IsNullOrWhiteSpace(defaults.NavigationProfileName))
            defaults.NavigationProfileName = null;

        if (defaults.AdjustCollisionArea is null || sprite.AdjustCollisionAreaByFrame && frame.Tilesheet is not null)
            defaults.AdjustCollisionArea = frame.CollisionAdjust;

        if (defaults.CollisionType is null || sprite.CollisionTypeByFrame && frame.Tilesheet is not null)
            defaults.CollisionType = frame.CollisionType;

        if (defaults.CollisionsEnabled == false)
            defaults.CollisionType = TileCollisionType.None;
        else if (defaults.CollisionsEnabled == true && defaults.CollisionType == TileCollisionType.None)
            defaults.CollisionType = TileCollisionType.Blocking;

        defaults.CollisionsEnabled ??= defaults.CollisionType != TileCollisionType.None;
    }

    private static SpriteOverrideDefinition? CaptureOverrides(SpriteConfigurationDefinition actual, SpriteConfigurationDefinition defaults)
    {
        SpriteOverrideDefinition? changes = null;

        if (!Equals(actual.Frame, defaults.Frame))
            (changes ??= new()).Frame = actual.Frame;

        if (!Equals(actual.RenderSize, defaults.RenderSize))
            (changes ??= new()).RenderSize = actual.RenderSize;

        if (!Equals(actual.Visible, defaults.Visible))
            (changes ??= new()).Visible = actual.Visible;

        if (!Equals(actual.ZOrder, defaults.ZOrder))
            (changes ??= new()).ZOrder = actual.ZOrder;

        if (!Equals(actual.Rotation, defaults.Rotation))
            (changes ??= new()).Rotation = actual.Rotation;

        if (!Equals(actual.HorizAlign, defaults.HorizAlign))
            (changes ??= new()).HorizAlign = actual.HorizAlign;

        if (!Equals(actual.VertAlign, defaults.VertAlign))
            (changes ??= new()).VertAlign = actual.VertAlign;

        if (!Equals(actual.NudgeX, defaults.NudgeX))
            (changes ??= new()).NudgeX = actual.NudgeX;

        if (!Equals(actual.NudgeY, defaults.NudgeY))
            (changes ??= new()).NudgeY = actual.NudgeY;

        if (!Equals(actual.EnableFog, defaults.EnableFog))
            (changes ??= new()).EnableFog = actual.EnableFog;

        if (!Equals(actual.AnimationKey, defaults.AnimationKey))
            (changes ??= new()).AnimationKey = actual.AnimationKey;

        bool changedMachine = !StringComparer.OrdinalIgnoreCase.Equals(actual.AnimationStateMachineKey, defaults.AnimationStateMachineKey);
        bool changedStates = !actual.ValidStates.SequenceEqual(defaults.ValidStates, StringComparer.OrdinalIgnoreCase);

        if (changedMachine)
            (changes ??= new()).AnimationStateMachineKey = actual.AnimationStateMachineKey;

        if (changedStates && (actual.ValidStates.Count != 0 || !changedMachine))
            (changes ??= new()).ValidStates = [.. actual.ValidStates];

        var implicitState = actual.AnimationStateMachineKey is { } machineKey
            ? AnimationManager.Instance.FindStateMachine(machineKey)?.DefaultState
            : actual.ValidStates.FirstOrDefault();
        var inheritedState = changedMachine || changedStates ? implicitState : defaults.CurrentState ?? implicitState;

        if (!StringComparer.OrdinalIgnoreCase.Equals(actual.CurrentState, inheritedState))
            (changes ??= new()).CurrentState = actual.CurrentState;

        if (!Equals(actual.StartAnimation, defaults.StartAnimation))
            (changes ??= new()).StartAnimation = actual.StartAnimation;

        if (!Equals(actual.CollisionProfileName, defaults.CollisionProfileName))
            (changes ??= new()).CollisionProfileName = actual.CollisionProfileName;

        if (!Equals(actual.NavigationProfileName, defaults.NavigationProfileName))
            (changes ??= new()).NavigationProfileName = actual.NavigationProfileName;

        if (!Equals(actual.AdjustCollisionArea, defaults.AdjustCollisionArea))
            (changes ??= new()).AdjustCollisionArea = actual.AdjustCollisionArea;

        if (!Equals(actual.AdjustCollisionAreaByFrame, defaults.AdjustCollisionAreaByFrame))
            (changes ??= new()).AdjustCollisionAreaByFrame = actual.AdjustCollisionAreaByFrame;

        if (!Equals(actual.CollisionType, defaults.CollisionType))
            (changes ??= new()).CollisionType = actual.CollisionType;

        if (!Equals(actual.CollisionTypeByFrame, defaults.CollisionTypeByFrame))
            (changes ??= new()).CollisionTypeByFrame = actual.CollisionTypeByFrame;

        if (!Equals(actual.CollisionsEnabled, defaults.CollisionsEnabled))
            (changes ??= new()).CollisionsEnabled = actual.CollisionsEnabled;

        return changes;
    }

    internal static void RollbackScenes(IEnumerable<Scene> scenes, Exception failure)
    {
        var errors = new List<Exception>();

        foreach (var scene in scenes.Reverse())
        {
            foreach (var layer in scene.SceneLayers.ToArray())
            {
                try
                {
                    SpriteManager.Instance.RemoveScenePlacements(layer);
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }

                try
                {
                    layer.Dispose();
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }

            try
            {
                scene.Dispose();
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
            finally
            {
                SceneManager.Instance.Unregister(scene);
            }
        }

        if (errors.Count > 0)
            throw new AggregateException("GSCN materialization and rollback failed.", [failure, .. errors]);
    }
}
