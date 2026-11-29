using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Physics.Collisions;

namespace Gondwana.Tests;

/// <summary>
/// Contains regression tests for tile transform geometry.
/// </summary>
public sealed class TileTransformGeometryTests
{
    /// <summary>
    /// Enumerates tile orientations for the parameterized geometry tests.
    /// </summary>
    /// <returns>The orientation values supplied to each test case.</returns>
    public static IEnumerable<object[]> Orientations()
    {
        yield return [TileTransform.Identity, 1, 2, 3, 4, false];
        yield return [TileTransform.Rotate90, 4, 1, 2, 3, true];
        yield return [TileTransform.Rotate180, 3, 4, 1, 2, false];
        yield return [TileTransform.Rotate270, 2, 3, 4, 1, true];
        yield return [TileTransform.FlipHorizontal, 3, 2, 1, 4, false];
        yield return [TileTransform.FlipVertical, 1, 4, 3, 2, false];
        yield return [TileTransform.FlipDiagonal, 2, 1, 4, 3, true];
        yield return [TileTransform.FlipAntiDiagonal, 4, 3, 2, 1, true];
    }

    /// <summary>
    /// Verifies transforms dimensions and directional metadata.
    /// </summary>
    /// <param name="transform">The transform value for this test case.</param>
    /// <param name="left">The left value for this test case.</param>
    /// <param name="top">The top value for this test case.</param>
    /// <param name="right">The right value for this test case.</param>
    /// <param name="bottom">The bottom value for this test case.</param>
    /// <param name="swap">The swap value for this test case.</param>
    [Theory]
    [MemberData(nameof(Orientations))]
    public void TransformsDimensionsAndDirectionalMetadata(
        TileTransform transform,
        int left,
        int top,
        int right,
        int bottom,
        bool swap)
    {
        Assert.Equal(
            new Spacing(
                left,
                top,
                right,
                bottom),
            TileTransformGeometry.TransformSpacing(
                new(
                    1,
                    2,
                    3,
                    4),
                transform));

        Assert.Equal(
            new CollisionAdjust(
                top,
                bottom,
                left,
                right),
            TileTransformGeometry.TransformCollisionAdjust(
                new(
                    2,
                    4,
                    1,
                    3),
                transform));

        Assert.Equal(
            swap ? new Size(20, 40) : new Size(40, 20),
            TileTransformGeometry.TransformSize(new(40, 20), transform));
    }

    /// <summary>
    /// Verifies composition matches sequential operations and has inverses.
    /// </summary>
    [Fact]
    public void CompositionMatchesSequentialOperationsAndHasInverses()
    {
        foreach (var current in Enum.GetValues<TileTransform>())
        {
            Assert.Contains(
                Enum.GetValues<TileTransform>(),
                operation => TileTransformGeometry.Compose(current, operation) == TileTransform.Identity);

            foreach (var operation in Enum.GetValues<TileTransform>())
            {
                var composed = TileTransformGeometry.Compose(current, operation);

                Assert.Equal(
                    TileTransformGeometry.TransformPoint(
                        TileTransformGeometry.TransformPoint(new(7, -3), current),
                        operation),
                    TileTransformGeometry.TransformPoint(new(7, -3), composed));

                Assert.Equal(
                    TileTransformGeometry.TransformSpacing(
                        TileTransformGeometry.TransformSpacing(
                            new(
                                1,
                                -2,
                                3,
                                -4),
                            current),
                        operation),
                    TileTransformGeometry.TransformSpacing(
                        new(
                            1,
                            -2,
                            3,
                            -4),
                        composed));
            }
        }
    }

    /// <summary>Verifies source axes scale before a quarter turn swaps the destination axes.</summary>
    [Fact]
    public void ScaledOverhangUsesSourceAxesBeforeOrientation()
    {
        var cell = new Rectangle(100, 100, 48, 24);
        var source = new Size(42, 42);
        var edges = new Spacing(4, 10, 6, 0);

        Assert.Equal(new Spacing(6, 8, 9, 0), TileTransformGeometry.ScaleOverhang(source, cell.Size, edges));
        Assert.Equal(
            new Rectangle(112, 82, 32, 63),
            TileTransformGeometry.GetVisualBounds(cell, source, edges, TileTransform.Rotate90));
    }

    /// <summary>Verifies signed overhang and legacy invalid footprint handling.</summary>
    [Fact]
    public void ScaledOverhangPreservesSignedEdgesAndInvalidAxisFallback()
    {
        Assert.Equal(
            new Spacing(-3, 40, 3, 40),
            TileTransformGeometry.ScaleOverhang(new Size(32, 32), new Size(48, 48), new Spacing(-2, 40, 2, 40)));
    }

    /// <summary>
    /// Verifies non square cell rotates around its center with oriented overhang.
    /// </summary>
    [Fact]
    public void NonSquareCellRotatesAroundItsCenterWithOrientedOverhang()
    {
        Assert.Equal(
            new Rectangle(
                6,
                -11,
                26,
                44),
            TileTransformGeometry.GetVisualBounds(
                new(
                    0,
                    0,
                    40,
                    20),
                new(
                    1,
                    2,
                    3,
                    4),
                TileTransform.Rotate90));
    }
}
