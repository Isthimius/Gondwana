using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class RuntimeCollectionAnimationTests : IDisposable
{
    private readonly Scene _scene = new();
    private readonly Tilesheet _sheet = new("collection-animation", new SKBitmap(32, 16));
    private readonly SceneLayer _layer;
    private readonly Cycle _cycle;

    public RuntimeCollectionAnimationTests()
    {
        EngineSimulationClock.BeginTimerDriven(0);
        _sheet.DefaultRegion.TileSize = new Size(16, 16);
        _layer = _scene.AddLayer(8, 1, 16, 16);
        var sequence = new FrameSequence([_sheet.GetFrame(0, 0), _sheet.GetFrame(1, 0)])
        {
            SequenceCycleType = CycleType.Repeating
        };

        _cycle = new Cycle(sequence, 0.1, "collection-animation");
    }

    [Fact]
    public void MissingCycleClearsSelectionAndStopsPlaybackUntilAnotherCycleIsSelected()
    {
        var tile = Start(0);
        var animator = tile.TileAnimator;

        Assert.Null(animator.SetCurrentCycle("collection-animation-missing"));
        animator.StartAnimation();

        Assert.Null(animator.CurrentCycle);
        Assert.False(animator.IsCycling);
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));

        animator.StartAnimation(_cycle.CycleKey);
        Assert.True(animator.IsCycling);
        Assert.Equal(_cycle.CycleKey, animator.CurrentCycle?.CycleKey);
    }

    [Fact]
    public void DefaultSequenceIsEmptyBeforeFirstMutation()
    {
        FrameSequence sequence = default;
        Assert.Empty(sequence);
        Assert.False(sequence.GetEnumerator().MoveNext());
        Assert.Throws<ArgumentOutOfRangeException>(() => sequence[0]);

        var first = _sheet.GetFrame(0, 0);
        sequence.AddFrame(first);
        Assert.Equal(first, Assert.Single(sequence));
        Assert.Equal(first, sequence[0]);
    }

    [Fact]
    public void RepeatedStartRegistersOnceAndDisposalUnregisters()
    {
        var tile = Start(0);
        tile.TileAnimator.StartAnimation();
        Assert.Single(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
        tile.Dispose();
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
    }

    [Fact]
    public void SelfRemovalDoesNotSkipTheFollowingAnimation()
    {
        var first = Start(0);
        var second = Start(1);
        int secondFrames = 0;
        first.TileAnimator.Cycled += _ => first.TileAnimator.StopAnimation();
        second.TileAnimator.Cycled += _ => secondFrames++;

        Advance(0.11);

        Assert.Equal(1, secondFrames);
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, first));
    }

    [Fact]
    public void CallbackAdditionWaitsUntilTheNextUpdate()
    {
        var first = Start(0);
        var added = Prepare(1);
        int addedFrames = 0;
        added.TileAnimator.Cycled += _ => addedFrames++;
        first.TileAnimator.Cycled += _ => added.TileAnimator.StartAnimation();

        Advance(0.11);

        Assert.Equal(0, addedFrames);
        Assert.Contains(added, AnimationManager.Instance.AnimatingTiles);
        Advance(0.12);
        Assert.Equal(1, addedFrames);
    }

    [Fact]
    public void RemovingAnUpcomingTileStillAdvancesUnrelatedTiles()
    {
        var first = Start(0);
        var removed = Start(1);
        var last = Start(2);
        int lastFrames = 0;
        first.TileAnimator.Cycled += _ => removed.Dispose();
        last.TileAnimator.Cycled += _ => lastFrames++;

        Advance(0.11);

        Assert.Equal(1, lastFrames);
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, removed));
    }

    [Fact]
    public void CallbackRestartEndsCatchUpUntilTheNextUpdate()
    {
        var tile = Start(0);
        int frames = 0;
        tile.TileAnimator.Cycled += _ =>
        {
            frames++;
            tile.TileAnimator.StopAnimation();
            tile.TileAnimator.StartAnimation();
        };

        Advance(0.35);

        Assert.Equal(1, frames);
        Assert.True(tile.TileAnimator.IsCycling);
        Assert.Single(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
    }

    [Fact]
    public void StoppedCallbackCanRestartWithAnotherCycleWithoutBeingOverwritten()
    {
        var tile = Start(0);
        var replacement = AnimationManager.Instance.GetCycle(_cycle.CycleKey);
        Assert.NotNull(replacement);
        tile.TileAnimator.Stopped += _ =>
        {
            tile.TileAnimator.CurrentCycle = replacement;
            tile.TileAnimator.StartAnimation();
        };

        tile.TileAnimator.StopAnimation();

        Assert.Same(replacement, tile.TileAnimator.CurrentCycle);
        Assert.True(tile.TileAnimator.IsCycling);
        Assert.Single(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
        Advance(0.11);
        Assert.Equal(1, replacement.Sequence.CurrentFrameIdx);
    }

    [Fact]
    public void RemovingEarlierRegistrationDoesNotSkipOrRepeatLaterAnimations()
    {
        var first = Start(0);
        var second = Start(1);
        var third = Start(2);
        int firstFrames = 0;
        int secondFrames = 0;
        int thirdFrames = 0;
        first.TileAnimator.Cycled += _ => firstFrames++;
        second.TileAnimator.Cycled += _ =>
        {
            secondFrames++;
            first.Dispose();
        };

        third.TileAnimator.Cycled += _ => thirdFrames++;
        Advance(0.11);
        Assert.Equal(1, firstFrames);
        Assert.Equal(1, secondFrames);
        Assert.Equal(1, thirdFrames);
    }

    [Fact]
    public void RestartingAnUpcomingRegistrationDefersItWithoutSkippingOthers()
    {
        var first = Start(0);
        var restarted = Start(1);
        var last = Start(2);
        int restartedFrames = 0;
        int lastFrames = 0;
        first.TileAnimator.Cycled += _ =>
        {
            restarted.TileAnimator.StopAnimation();
            restarted.TileAnimator.StartAnimation();
        };

        restarted.TileAnimator.Cycled += _ => restartedFrames++;
        last.TileAnimator.Cycled += _ => lastFrames++;
        Advance(0.11);
        Assert.Equal(0, restartedFrames);
        Assert.Equal(1, lastFrames);
        Advance(0.12);
        Assert.Equal(1, restartedFrames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallbackCycleReassignmentEndsTheCurrentCatchUp(bool clear)
    {
        var tile = Start(0);
        var replacement = AnimationManager.Instance.GetCycle(_cycle.CycleKey);
        Assert.NotNull(replacement);
        int frames = 0;
        tile.TileAnimator.Cycled += _ =>
        {
            frames++;
            tile.TileAnimator.CurrentCycle = clear ? null : replacement;
        };

        Advance(0.35);
        Assert.Equal(1, frames);
        Assert.Equal(!clear, tile.TileAnimator.IsCycling);
        Assert.Equal(0, replacement.Sequence.CurrentFrameIdx);
    }

    [Fact]
    public void SelfDisposalEndsCatchUpAndCannotRestart()
    {
        var tile = Start(0);
        int frames = 0;
        tile.TileAnimator.Cycled += _ =>
        {
            frames++;
            tile.Dispose();
        };

        Advance(0.35);
        tile.TileAnimator.StartAnimation();
        Assert.Equal(1, frames);
        Assert.False(tile.TileAnimator.IsCycling);
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, item => ReferenceEquals(item, tile));
    }

    [Fact]
    public void PendingSpriteDisposalPreventsAnimationStart()
    {
        var sprite = SpriteManager.Instance.CreateSprite(_layer, _sheet.GetFrame(0, 0));

        try
        {
            sprite.TileAnimator.SetCurrentCycle(_cycle.CycleKey);
            int started = 0;
            sprite.TileAnimator.Started += _ => started++;
            sprite.Dispose();
            sprite.TileAnimator.StartAnimation();
            Assert.Equal(0, started);
            Assert.False(sprite.TileAnimator.IsCycling);
            Assert.False(sprite.IsDisposed);
            Assert.True(SpriteManager.Instance.Contains(sprite));
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Theory]
    [InlineData("before", 0, 0)]
    [InlineData("bounds", 0, 1)]
    [InlineData("cycled", 1, 1)]
    public void PendingSpriteDisposalEndsAnimationCallbacksWithoutImmediateTeardown(
        string disposalSite, int expectedFrames, int expectedBoundsChanges)
    {
        var sprite = SpriteManager.Instance.CreateSprite(_layer, _sheet.GetFrame(0, 0));

        try
        {
            sprite.CollisionsEnabled = true;
            var collider = sprite.Collider;
            sprite.TileAnimator.StartAnimation(_cycle.CycleKey);
            int frames = 0;
            int boundsChanges = 0;
            int disposed = 0;
            sprite.Disposing += _ => disposed++;
            sprite.VisualBoundsChanged += _ =>
            {
                boundsChanges++;

                if (disposalSite == "bounds")
                    sprite.Dispose();
            };

            sprite.TileAnimator.Cycled += _ =>
            {
                frames++;

                if (disposalSite == "cycled")
                    sprite.Dispose();
            };

            if (disposalSite == "before")
                sprite.Dispose();

            Advance(0.35);
            Advance(0.45);
            Assert.Equal(expectedFrames, frames);
            Assert.Equal(expectedBoundsChanges, boundsChanges);
            Assert.Equal(0, disposed);
            Assert.False(sprite.IsDisposed);
            Assert.True(SpriteManager.Instance.Contains(sprite));
            Assert.Same(collider, sprite.Collider);
            Assert.Contains(collider!, _layer.ColliderRegistry.DynamicColliders);

            SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());
            Assert.Equal(1, disposed);
            Assert.True(sprite.IsDisposed);
            Assert.False(SpriteManager.Instance.Contains(sprite));
            Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, tile => ReferenceEquals(tile, sprite));
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Fact]
    public void ReentrantAdvanceIsIgnoredAndThrowingCallbacksReleaseThePass()
    {
        var tile = Start(0);
        int frames = 0;
        void Callback(AnimatorEventArgs args)
        {
            frames++;
            Advance(0.5);
            throw new InvalidOperationException("callback");
        }

        tile.TileAnimator.Cycled += Callback;
        Assert.Throws<InvalidOperationException>(() => Advance(0.11));
        Assert.Equal(1, frames);
        tile.TileAnimator.Cycled -= Callback;
        tile.TileAnimator.Cycled += _ => frames++;
        Advance(0.21);
        Assert.Equal(2, frames);
    }

    [Fact]
    public void InspectionIsReadOnlyAndSteadyAdvancementDoesNotAllocate()
    {
        var tile = Start(0);
        var view = AnimationManager.Instance.AnimatingTiles;
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)view).Remove(tile));
        Assert.Same(view, AnimationManager.Instance.AnimatingTiles);

        for (int i = 0; i < 100; i++)
            AnimationManager.Instance.Update(0);

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
            AnimationManager.Instance.Update(0);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        tile.TileAnimator.StopAnimation();
        Assert.DoesNotContain(view, item => ReferenceEquals(item, tile));
    }

    private SceneLayerTile Prepare(int column)
    {
        var tile = _layer[column, 0]!;
        tile.CurrentFrame = _sheet.GetFrame(0, 0);
        tile.EnableAnimator = true;
        tile.TileAnimator.SetCurrentCycle(_cycle.CycleKey);
        return tile;
    }

    private SceneLayerTile Start(int column)
    {
        var tile = Prepare(column);
        tile.TileAnimator.StartAnimation();
        return tile;
    }

    private static void Advance(double seconds)
    {
        long tick = (long)(seconds * HighResTimer.TicksPerSecond);

        AnimationManager.Instance.Update(tick);
    }

    public void Dispose()
    {
        _scene.Dispose();
        _cycle.Dispose();
        _sheet.Dispose();
        EngineSimulationClock.UseWallClock();
    }
}
