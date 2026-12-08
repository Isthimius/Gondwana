using System.Drawing;
using Newtonsoft.Json;

namespace Gondwana.Physics.Collisions;

/// <summary>
/// Per-edge inset amounts applied to visual bounds to produce a collision rectangle.
/// </summary>
/// <remarks>
/// <para>
/// Positive values move the corresponding edge inward toward the center of the
/// rectangle. Negative values move the edge outward, expanding the rectangle.
/// </para>
/// </remarks>
public struct CollisionAdjust : IEquatable<CollisionAdjust>
{
    /// <summary>
    /// Gets or sets the number of pixels by which to inset the top edge.
    /// </summary>
    [JsonProperty]
    public int Top { get; set; }

    /// <summary>
    /// Gets or sets the number of pixels by which to inset the bottom edge.
    /// </summary>
    [JsonProperty]
    public int Bottom { get; set; }

    /// <summary>
    /// Gets or sets the number of pixels by which to inset the left edge.
    /// </summary>
    [JsonProperty]
    public int Left { get; set; }

    /// <summary>
    /// Gets or sets the number of pixels by which to inset the right edge.
    /// </summary>
    [JsonProperty]
    public int Right { get; set; }

    /// <summary>
    /// Represents an adjustment with no pixel offsets.
    /// </summary>
    public static readonly CollisionAdjust None = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CollisionAdjust"/> struct.
    /// </summary>
    /// <param name="top">The signed inset amount for the top edge.</param>
    /// <param name="bottom">The signed inset amount for the bottom edge.</param>
    /// <param name="left">The signed inset amount for the left edge.</param>
    /// <param name="right">The signed inset amount for the right edge.</param>
    public CollisionAdjust(
        int top,
        int bottom,
        int left,
        int right)
    {
        Top = top;
        Bottom = bottom;
        Left = left;
        Right = right;
    }

    /// <summary>
    /// Applies this adjustment to the supplied rectangle.
    /// </summary>
    /// <remarks>
    /// Insets use the supplied rectangle's coordinate space. If they consume an axis,
    /// that dimension becomes zero rather than negative.
    /// Empty collision areas do not participate in collision queries.
    /// </remarks>
    /// <param name="rectangle">The unadjusted visual rectangle.</param>
    /// <returns>The derived collision rectangle.</returns>
    public readonly Rectangle ApplyTo(Rectangle rectangle)
    {
        int left = rectangle.Left + Left;
        int top = rectangle.Top + Top;

        return Rectangle.FromLTRB(
            left,
            top,
            Math.Max(left, rectangle.Right - Right),
            Math.Max(top, rectangle.Bottom - Bottom));
    }

    /// <summary>Scales source-frame insets to rendered world pixels without changing authored values.</summary>
    internal readonly CollisionAdjust Scale(Size sourceSize, Size destinationSize)
    {
        double scaleX = sourceSize.Width > 0 ? (double)destinationSize.Width / sourceSize.Width : 1d;
        double scaleY = sourceSize.Height > 0 ? (double)destinationSize.Height / sourceSize.Height : 1d;

        return new CollisionAdjust(
            ScaleEdge(Top, scaleY),
            ScaleEdge(Bottom, scaleY),
            ScaleEdge(Left, scaleX),
            ScaleEdge(Right, scaleX));
    }

    private static int ScaleEdge(int edge, double scale) =>
        (int)Math.Round(edge * scale, MidpointRounding.AwayFromZero);

    /// <inheritdoc/>
    public readonly bool Equals(CollisionAdjust other) =>
        Top == other.Top &&
        Bottom == other.Bottom &&
        Left == other.Left &&
        Right == other.Right;

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) =>
        obj is CollisionAdjust other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode() =>
        HashCode.Combine(
            Top,
            Bottom,
            Left,
            Right);

    /// <summary>
    /// Determines whether two adjustments are equal.
    /// </summary>
    /// <param name="left">The left.</param>
    /// <param name="right">The right.</param>
    /// <returns><see langword="true"/> if the operands are equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(CollisionAdjust left, CollisionAdjust right) =>
        left.Equals(right);

    /// <summary>
    /// Determines whether two adjustments are not equal.
    /// </summary>
    /// <param name="left">The left.</param>
    /// <param name="right">The right.</param>
    /// <returns><see langword="true"/> if the operands are not equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(CollisionAdjust left, CollisionAdjust right) =>
        !left.Equals(right);
}
