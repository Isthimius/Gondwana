using Gondwana.Drawing.Coordinates;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Gondwana.Navigation;

/// <summary>
/// Sides of a cell in the layer's grid. Combine flags to allow multiple directions.
/// The layer's coordinate system determines which directions have neighbors.
/// </summary>
[Flags]
[JsonConverter(typeof(StringEnumConverter))]
public enum NavigationDirections
{
    /// <summary>No sides.</summary>
    None = 0,

    /// <summary>North.</summary>
    N = 1 << (int)CardinalDirections.N,

    /// <summary>Northeast.</summary>
    NE = 1 << (int)CardinalDirections.NE,

    /// <summary>East.</summary>
    E = 1 << (int)CardinalDirections.E,

    /// <summary>Southeast.</summary>
    SE = 1 << (int)CardinalDirections.SE,

    /// <summary>South.</summary>
    S = 1 << (int)CardinalDirections.S,

    /// <summary>Southwest.</summary>
    SW = 1 << (int)CardinalDirections.SW,

    /// <summary>West.</summary>
    W = 1 << (int)CardinalDirections.W,

    /// <summary>Northwest.</summary>
    NW = 1 << (int)CardinalDirections.NW,

    /// <summary>All available sides.</summary>
    All = N | NE | E | SE | S | SW | W | NW
}
