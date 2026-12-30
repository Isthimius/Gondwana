using System.Drawing;

namespace Gondwana.Navigation;

/// <summary>
/// A snapshot shared by units heading to the same goal under the same rules.
/// Rebuild it after changes to the map, profile or external costs.
/// </summary>
public sealed class DistanceField
{
    private readonly Dictionary<Point, double> _distances;
    private readonly Dictionary<Point, Point> _nextSteps;

    internal DistanceField(
        Point destination,
        Dictionary<Point, double> distances,
        Dictionary<Point, Point> nextSteps)
    {
        Destination = destination;
        _distances = distances;
        _nextSteps = nextSteps;
    }

    public Point Destination { get; }

    /// <summary>Returns the cost to reach the destination or positive infinity if unreachable.</summary>
    public double GetDistance(Point from) => _distances.GetValueOrDefault(from, double.PositiveInfinity);

    /// <summary>Returns the first step toward the goal, or null at the goal and for unreachable cells.</summary>
    public Point? GetNextStep(Point from) => _nextSteps.TryGetValue(from, out var next) ? next : null;
}
