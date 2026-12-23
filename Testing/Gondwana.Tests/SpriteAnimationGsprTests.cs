using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Regression coverage for persisted sprite-to-Cycle associations.</summary>
[Collection("Global engine state")]
public sealed class SpriteAnimationGsprTests
{
    [Fact]
    public void CycleCloneRetainsHideOnCompletion()
    {
        using var tilesheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "cycle-clone-" + Guid.NewGuid(),
            new SKBitmap(16, 16));

        using var registered = new Cycle(
            new FrameSequence(tilesheet.GetFrame(0, 0)),
            .1,
            "cycle-clone-" + Guid.NewGuid(),
            hideTileOnCycleEnd: true);

        var copy = AnimationManager.Instance.GetCycle(registered.CycleKey);
        Assert.NotNull(copy);
        Assert.NotSame(registered, copy);
        Assert.True(copy.HideTileOnCycleEnd);
        Assert.Equal(registered.CycleKey, copy.CycleKey);
    }

    [Fact]
    public void RoundTripAssignsIndependentCycleCopiesAndRestoresPlaybackIntent()
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "gspr-animation-" + Guid.NewGuid(),
            new SKBitmap(32, 16));

        sheet.DefaultRegion.TileSize = new Size(16, 16);
        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            2,
            16,
            16);

        var key = "walk-" + Guid.NewGuid();

        using var registered = new Cycle(
            new FrameSequence(
            [
                sheet.GetFrame(0, 0), sheet.GetFrame(1, 0)
            ]),
            .1,
            key,
            hideTileOnCycleEnd: true);

        var template = SpriteManager.Instance.CreateTemplate("animated-origin-" + Guid.NewGuid());
        template.Frame = sheet.GetFrame(0, 0);
        var originalA = SpriteManager.Instance.CreateSprite(template, layer, Vector2.Zero, "animated-a");
        var originalB = SpriteManager.Instance.CreateSprite(template, layer, Vector2.Zero, "animated-b");
        var restored = new List<Sprite>();

        try
        {
            originalA.TileAnimator.StartAnimation(key);
            originalB.TileAnimator.SetCurrentCycle(key);
            Assert.True(originalA.TileAnimator.IsCycling);
            Assert.False(originalB.TileAnimator.IsCycling);

            var definition = SceneDefinitionSerializer.Instance.FromScene(scene);
            definition.ID += "-restored";
            var json = SceneDefinitionSerializer.Instance.ToJson(definition);
            Assert.DoesNotContain("\"Animator\"", json);
            Assert.Contains("\"AnimationKey\"", json);
            var persisted = SceneDefinitionSerializer.Instance.FromJson(json);
            Assert.All(persisted.Layers[0].Sprites, entry =>
            {
                Assert.Equal(template.Key, entry.TemplateKey);
                Assert.Equal(key, entry.Overrides!.AnimationKey);
            });

            Assert.True(persisted.Layers[0].Sprites[0].Overrides!.StartAnimation);
            Assert.Null(persisted.Layers[0].Sprites[1].Overrides!.StartAnimation);

            using var copy = SceneDefinitionSerializer.Instance.ToScene(persisted);
            restored.AddRange(SpriteManager.Instance.AllSprites.Where(sprite => sprite.SceneLayer.Scene == copy));
            var first = restored[0].TileAnimator;
            var second = restored[1].TileAnimator;
            Assert.True(first.IsCycling);
            Assert.False(second.IsCycling);
            Assert.NotNull(first.CurrentCycle);
            Assert.NotNull(second.CurrentCycle);
            Assert.Equal(key, first.CurrentCycle.CycleKey);
            Assert.NotSame(first.CurrentCycle, second.CurrentCycle);
            Assert.NotSame(registered, first.CurrentCycle);
            Assert.True(first.CurrentCycle.HideTileOnCycleEnd);
            Assert.True(second.CurrentCycle.HideTileOnCycleEnd);
            first.CurrentCycle.Sequence.AdvanceFrame();

            Assert.NotEqual(
                first.CurrentCycle.Sequence.CurrentFrameIdx,
                second.CurrentCycle.Sequence.CurrentFrameIdx);
        }
        finally
        {
            foreach (var sprite in restored.Append(originalA).Append(originalB))
            {
                SpriteManager.Instance.RemoveImmediately(sprite);
            }

            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void MissingAnimationRollsBackTheEntireIncomingSpriteCollection()
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "gspr-missing-cycle-" + Guid.NewGuid(),
            new SKBitmap(16, 16));

        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            2,
            16,
            16);

        var key = "known-" + Guid.NewGuid();
        using var registered = new Cycle(new FrameSequence(sheet.GetFrame(0, 0)), .1, key);
        var template = SpriteManager.Instance.CreateTemplate("rollback-animation-" + Guid.NewGuid());
        template.Frame = sheet.GetFrame(0, 0);
        template.AnimationKey = key;
        template.StartAnimation = true;
        var definition = SceneDefinitionSerializer.Instance.FromScene(scene);
        definition.ID += "-rollback";

        try
        {
            foreach (var name in new[] { "first", "second" })
                definition.Layers[0].Sprites.Add(new()
                {
                    Nickname = name,
                    TemplateKey = template.Key
                });

            definition.Layers[0].Sprites[1].Overrides = new() { AnimationKey = "missing-" + Guid.NewGuid() };
            var before = SpriteManager.Instance.AllSprites.ToArray();
            Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToScene(definition));
            Assert.Equal(before, SpriteManager.Instance.AllSprites);
        }
        finally
        {
            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void DefaultTemplateHasNoAnimationAssignment()
    {
        var entry = SpriteDefinitionSerializer.Instance.FromJson("""{"Key":"default"}""");

        Assert.Null(entry.AnimationKey);
        Assert.False(entry.StartAnimation);
    }

    [Fact]
    public void StartAnimationNeedsAnAnimationKey()
    {
        var definition = new SpriteDefinition
        {
            Key = "invalid",
            StartAnimation = true
        };

        Assert.Contains(
            SpriteDefinitionValidator.Validate(definition),
            error => error.Contains("StartAnimation requires AnimationKey", StringComparison.Ordinal));
    }

    [Fact]
    public void AnimationSourcesRejectKeysThatDifferOnlyByCase()
    {
        var definition = new SpriteDefinition
        {
            AnimationSources =
            [
                SpriteAnimationSourceDefinition.Loose("idle", "idle.gani"),
                SpriteAnimationSourceDefinition.Loose("IDLE", "another.gani")
            ]
        };

        Assert.Contains(
            SpriteDefinitionValidator.Validate(definition),
            error => error.Contains("duplicate AnimationSources identity", StringComparison.Ordinal));
    }
}
