using System.Drawing;

namespace Gondwana.Navigation;

/// <summary>
/// Per-unit terrain rules. Unlisted terrain keeps its grid cost.
/// Grid obstacles remain closed to everyone who shares the grid.
/// </summary>
public sealed class NavigationProfile
{
    private readonly Dictionary<string, double> _rules = new(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<KeyValuePair<string, double>> TerrainRules => _rules;

    /// <summary>Sets an absolute entry cost for the named terrain.</summary>
    public NavigationProfile Allow(string terrain, double cost = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(terrain);
        ValidateCost(cost);
        _rules[terrain] = cost;
        return this;
    }

    /// <summary>Forbids this terrain for callers using this profile.</summary>
    public NavigationProfile Block(string terrain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(terrain);
        _rules[terrain] = double.PositiveInfinity;
        return this;
    }

    /// <summary>
    /// Optional function of (from, to, entry cost). Return a cost of at least one,
    /// or positive infinity to forbid the move. Keep the rules stable during a query.
    /// </summary>
    public Func<Point, Point, double, double>? AdjustCost { get; init; }

    internal double EntryCost(string terrain, double fallback) => _rules.GetValueOrDefault(terrain, fallback);

    internal static void ValidateCost(double cost)
    {
        if (!double.IsFinite(cost) || cost < 1 || cost > NavigationGrid.MaximumTraversalCost)
            throw new ArgumentOutOfRangeException(nameof(cost), "Cost must be between 1 and NavigationGrid.MaximumTraversalCost.");
    }
}
