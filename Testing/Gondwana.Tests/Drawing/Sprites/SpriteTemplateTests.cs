using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Sprites;

[Collection("Global engine state")]
public sealed class SpriteTemplateTests : IDisposable
{
    private readonly SpriteManager _manager = SpriteManager.Instance;
    private readonly List<Sprite> _sprites = new();
    private readonly List<SpriteTemplate> _templates = new();
    private readonly Scene _scene = new();
    private readonly Tilesheet _sheet;
    private readonly SceneLayer _layer;

    public SpriteTemplateTests()
    {
        _sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "sprite-template-" + Guid.NewGuid(),
            new SKBitmap(32, 16));
        _sheet.DefaultRegion.TileSize = new Size(16, 16);
        _layer = _scene.AddLayer(8, 8, 32, 24);
    }

    [Fact]
    public void TemplateRegistrationDoesNotCreateLiveSprites()
    {
        var before = _manager.AllSprites.ToArray();
        int templates = _manager.TemplateCount;
        var snapshot = _manager.AllTemplates;
        int animations = AnimationManager.Instance.ActiveAnimationCount;
        int colliders = _layer.ColliderRegistry.DynamicColliders.Count();

        var template = CreateTemplate("Goblin");
        template.Frame = _sheet.GetFrame(0, 0);
        template.CollisionsEnabled = true;

        Assert.Equal("Goblin", template.Key);
        Assert.Same(template, _manager.GetTemplate("gOBLIN"));
        Assert.True(_manager.ContainsTemplate(template));
        Assert.Contains(template, _manager.AllTemplates);
        Assert.Equal(templates + 1, _manager.TemplateCount);
        Assert.Equal(templates, snapshot.Count);
        Assert.Equal(before, _manager.AllSprites);
        Assert.Equal(animations, AnimationManager.Instance.ActiveAnimationCount);
        Assert.Equal(colliders, _layer.ColliderRegistry.DynamicColliders.Count());
        Assert.Throws<ArgumentException>(() => _manager.CreateTemplate(" "));
        Assert.Throws<InvalidOperationException>(() => _manager.CreateTemplate("goblin"));
        Assert.Equal(templates + 1, _manager.TemplateCount);
    }

    [Fact]
    public void LiveAndClonedSpritesRetainTheirExactOriginAfterReplacement()
    {
        var original = CreateTemplate("Origin");
        original.Visible = true;
        var live = Track(_manager.CreateSprite(original, _layer, Vector2.Zero));
        var ordinary = Track(_manager.CreateSprite(_layer, original.Frame));
        var otherLayer = _scene.AddLayer(2, 2, 16, 16);

        Assert.Same(original, live.Template);
        Assert.Null(ordinary.Template);
        Assert.Same(original, Track(_manager.CloneSprite(live, otherLayer)).Template);
        Assert.Null(Track(_manager.CloneSprite(ordinary)).Template);
        Assert.True(_manager.RemoveTemplate(original));
        var replacement = CreateTemplate("Origin");
        original.Visible = false;
        Assert.True(live.Visible);
        Assert.Same(original, live.Template);
        Assert.NotSame(replacement, live.Template);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnspecifiedSizeAndCollisionSettingsPreserveExistingCreationDefaults(bool sizeToLayer)
    {
        bool previous = _manager.SizeNewSpritesToSceneLayer;

        try
        {
            _manager.SizeNewSpritesToSceneLayer = sizeToLayer;
            var frame = _sheet.GetFrame(0, 0);
            frame.CollisionType = TileCollisionType.Trigger;
            frame.CollisionAdjust = new CollisionAdjust(1, 2, 3, 4);
            var ordinary = Track(_manager.CreateSprite(_layer, frame));
            var template = CreateTemplate("Default");
            template.Frame = frame;
            var instance = Track(_manager.CreateSprite(template, _layer, Vector2.Zero));

            Assert.Equal(ordinary.RenderSize, instance.RenderSize);
            Assert.Equal(sizeToLayer ? new Size(32, 24) : new Size(16, 16), instance.RenderSize);
            Assert.Equal(ordinary.Visible, instance.Visible);
            Assert.Equal(ordinary.ZOrder, instance.ZOrder);
            Assert.Equal(ordinary.HorizAlign, instance.HorizAlign);
            Assert.Equal(ordinary.VertAlign, instance.VertAlign);
            Assert.Equal(ordinary.CollisionProfileName, instance.CollisionProfileName);
            Assert.Equal(TileCollisionType.Trigger, instance.CollisionType);
            Assert.Equal(frame.CollisionAdjust, instance.AdjustCollisionArea);
            Assert.True(instance.CollisionsEnabled);
        }
        finally
        {
            _manager.SizeNewSpritesToSceneLayer = previous;
        }
    }

    [Fact]
    public void InstantiationCopiesConfigurationAndKeepsLiveSpritesIndependent()
    {
        var adjust = new CollisionAdjust(1, 2, 3, 4);
        var template = CreateTemplate("Goblin");
        template.Frame = _sheet.GetFrame(1, 0);
        template.Visible = true;
        template.RenderSize = new Size(23, 45);
        template.ZOrder = 3;
        template.Rotation = -90;
        template.HorizAlign = HorizontalAlignment.Right;
        template.VertAlign = VerticalAlignment.Middle;
        template.NudgeX = 2;
        template.NudgeY = -3;
        template.EnableFog = true;
        template.CollisionProfileName = CollisionProfileNames.Projectile;
        template.CollisionType = TileCollisionType.Trigger;
        template.AdjustCollisionArea = adjust;
        template.CollisionsEnabled = true;

        using var otherScene = new Scene();
        var otherLayer = otherScene.AddLayer(8, 8, 20, 20);
        var first = Track(_manager.CreateSprite(template, _layer, new Vector2(2.5f, 3), "guard1"));
        var second = Track(_manager.CreateSprite(template, otherLayer, new Vector2(5, 6), "guard2"));

        Assert.Same(_layer, first.SceneLayer);
        Assert.Same(otherLayer, second.SceneLayer);
        Assert.Equal(new Vector2(2.5f, 3), first.GetPosition());
        Assert.Equal(new Vector2(5, 6), second.GetPosition());
        Assert.Equal("guard1", first.Nickname);
        Assert.Equal("guard2", second.Nickname);
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotSame(first.Movement, second.Movement);
        Assert.NotSame(first.TileAnimator, second.TileAnimator);
        Assert.NotSame(first.Collider, second.Collider);
        Assert.NotSame(first.ValueBag, second.ValueBag);

        Assert.Equal(template.Frame, first.CurrentFrame);
        Assert.Equal(template.RenderSize, first.RenderSize);
        Assert.True(first.Visible);
        Assert.Equal(3, first.ZOrder);
        Assert.Equal(270f, first.Rotation);
        Assert.Equal(template.HorizAlign, first.HorizAlign);
        Assert.Equal(template.VertAlign, first.VertAlign);
        Assert.Equal(2, first.NudgeX);
        Assert.Equal(-3, first.NudgeY);
        Assert.True(first.EnableFog);
        Assert.Equal(CollisionProfileNames.Projectile, first.CollisionProfileName);
        Assert.Equal(TileCollisionType.Trigger, first.CollisionType);
        Assert.Equal(adjust, first.AdjustCollisionArea);
        Assert.True(first.CollisionsEnabled);
        Assert.Contains(first.Collider!, _layer.ColliderRegistry.DynamicColliders);
        Assert.Contains(second.Collider!, otherLayer.ColliderRegistry.DynamicColliders);

        first.Rotation = 45;
        first.RenderSize = new Size(10, 12);
        first.CollisionsEnabled = false;
        template.RenderSize = new Size(60, 70);
        template.Visible = false;

        Assert.Equal(270f, second.Rotation);
        Assert.Equal(new Size(23, 45), second.RenderSize);
        Assert.True(second.CollisionsEnabled);
        Assert.True(second.Visible);
        Assert.Equal(-90f, template.Rotation);

        var third = Track(_manager.CreateSprite(template, _layer, Vector2.Zero));
        Assert.Equal(new Size(60, 70), third.RenderSize);
        Assert.False(third.Visible);

        // Detach the sprite before disposing its destination scene.
        _manager.RemoveImmediately(second);
        _sprites.Remove(second);
    }

    [Fact]
    public void AnimationPlaybackIsIndependentAndCreationEventSeesConfiguredSprite()
    {
        var sequence = new FrameSequence([_sheet.GetFrame(0, 0), _sheet.GetFrame(1, 0)])
        {
            SequenceCycleType = CycleType.Repeating
        };
        using var cycle = new Cycle(sequence, .1, "template-animation-" + Guid.NewGuid());
        var template = CreateTemplate("Animated");
        template.Frame = _sheet.GetFrame(0, 0);
        template.AnimationKey = cycle.CycleKey;
        template.StartAnimation = true;
        template.Visible = true;
        template.RenderSize = new Size(20, 30);
        var observed = new List<Sprite>();

        void Observe(Sprite sprite)
        {
            Assert.True(sprite.Visible);
            Assert.Equal(new Size(20, 30), sprite.RenderSize);
            Assert.Equal(new Vector2(2, 3), sprite.GetPosition());
            Assert.True(sprite.TileAnimator.IsCycling);
            Assert.Equal(cycle.CycleKey, sprite.TileAnimator.CurrentCycle?.CycleKey);
            observed.Add(sprite);
        }

        _manager.SpriteCreated += Observe;

        try
        {
            var first = Track(_manager.CreateSprite(template, _layer, new Vector2(2, 3)));
            var second = Track(_manager.CreateSprite(template, _layer, new Vector2(2, 3)));
            Assert.Equal(new[] { first, second }, observed);
            Assert.NotNull(first.TileAnimator.CurrentCycle);
            Assert.NotNull(second.TileAnimator.CurrentCycle);
            Assert.NotSame(cycle, first.TileAnimator.CurrentCycle);
            Assert.NotSame(first.TileAnimator.CurrentCycle, second.TileAnimator.CurrentCycle);
            first.TileAnimator.CurrentCycle.Sequence.AdvanceFrame();
            Assert.Equal(1, first.TileAnimator.CurrentCycle.Sequence.CurrentFrameIdx);
            Assert.Equal(0, second.TileAnimator.CurrentCycle.Sequence.CurrentFrameIdx);
            Assert.Equal(0, cycle.Sequence.CurrentFrameIdx);
        }
        finally
        {
            _manager.SpriteCreated -= Observe;
        }

        template.StartAnimation = false;
        var stopped = Track(_manager.CreateSprite(template, _layer, Vector2.Zero));
        Assert.Equal(cycle.CycleKey, stopped.TileAnimator.CurrentCycle?.CycleKey);
        Assert.False(stopped.TileAnimator.IsCycling);
    }

    [Fact]
    public void MissingDependenciesAndInvalidPlacementDoNotPublishOrRegisterSprites()
    {
        var before = _manager.AllSprites.ToArray();
        int colliders = _layer.ColliderRegistry.DynamicColliders.Count();
        int animations = AnimationManager.Instance.ActiveAnimationCount;
        int created = 0;
        void Observe(Sprite _) => created++;
        _manager.SpriteCreated += Observe;

        try
        {
            var template = CreateTemplate("Invalid");
            template.Frame = _sheet.GetFrame(0, 0);
            template.CollisionsEnabled = true;
            template.AnimationKey = "missing-" + Guid.NewGuid();
            template.StartAnimation = true;

            Assert.Throws<InvalidOperationException>(() => _manager.CreateSprite(template, _layer, Vector2.Zero));
            template.AnimationKey = null;
            Assert.Throws<ArgumentException>(() => _manager.CreateSprite(template, _layer, Vector2.Zero));
            template.StartAnimation = false;
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _manager.CreateSprite(template, _layer, new Vector2(float.NaN, 0)));
            template.CollisionProfileName = "missing-" + Guid.NewGuid();
            Assert.Throws<KeyNotFoundException>(() => _manager.CreateSprite(template, _layer, Vector2.Zero));
            Assert.Equal(before, _manager.AllSprites);
            Assert.Equal(colliders, _layer.ColliderRegistry.DynamicColliders.Count());
            Assert.Equal(animations, AnimationManager.Instance.ActiveAnimationCount);
            Assert.Equal(0, created);
        }
        finally
        {
            _manager.SpriteCreated -= Observe;
        }
    }

    [Fact]
    public void CreationCallbackFailureRollsBackSpriteColliderAndAnimationMembership()
    {
        using var cycle = new Cycle(
            new FrameSequence(_sheet.GetFrame(0, 0)),
            .1,
            "template-rollback-" + Guid.NewGuid());
        var template = CreateTemplate("Rollback");
        template.Frame = _sheet.GetFrame(0, 0);
        template.AnimationKey = cycle.CycleKey;
        template.StartAnimation = true;
        template.CollisionsEnabled = true;
        var before = _manager.AllSprites.ToArray();
        int colliders = _layer.ColliderRegistry.DynamicColliders.Count();
        int animations = AnimationManager.Instance.ActiveAnimationCount;
        Sprite? failed = null;

        void Fail(Sprite sprite)
        {
            failed = sprite;
            throw new InvalidOperationException("Creation failed.");
        }

        _manager.SpriteCreated += Fail;

        try
        {
            Assert.Throws<InvalidOperationException>(() => _manager.CreateSprite(template, _layer, Vector2.Zero));
            Assert.NotNull(failed);
            Assert.Equal(before, _manager.AllSprites);
            Assert.Equal(colliders, _layer.ColliderRegistry.DynamicColliders.Count());
            Assert.Equal(animations, AnimationManager.Instance.ActiveAnimationCount);
            Assert.Null(failed.Collider);
            Assert.False(failed.TileAnimator.IsCycling);
        }
        finally
        {
            _manager.SpriteCreated -= Fail;
        }
    }

    [Fact]
    public void RemovingTemplateDoesNotRemoveLiveSpritesOrReplacement()
    {
        var template = CreateTemplate("Replacement");
        template.Frame = _sheet.GetFrame(0, 0);
        var sprite = Track(_manager.CreateSprite(template, _layer, Vector2.Zero));

        Assert.True(_manager.RemoveTemplate("replacement"));
        Assert.False(_manager.ContainsTemplate(template));
        Assert.Null(_manager.GetTemplate("Replacement"));
        Assert.True(_manager.Contains(sprite));
        Assert.Throws<InvalidOperationException>(() => _manager.CreateSprite(template, _layer, Vector2.Zero));

        var replacement = CreateTemplate("Replacement");
        Assert.False(_manager.RemoveTemplate(template));
        Assert.Same(replacement, _manager.GetTemplate("Replacement"));
        Assert.Contains(replacement, _manager.AllTemplates);
        Assert.True(_manager.RemoveTemplate(replacement));
        Assert.False(_manager.RemoveTemplate(replacement));
        Assert.True(_manager.Contains(sprite));
    }

    private SpriteTemplate CreateTemplate(string key)
    {
        var template = _manager.CreateTemplate(key);
        _templates.Add(template);
        return template;
    }

    private Sprite Track(Sprite sprite)
    {
        _sprites.Add(sprite);
        return sprite;
    }

    public void Dispose()
    {
        foreach (var sprite in _sprites)
            _manager.RemoveImmediately(sprite);

        foreach (var template in _templates)
            _manager.RemoveTemplate(template);

        _scene.Dispose();
        _sheet.Dispose();
    }
}
