using Gondwana.Games.Spot.Game;

namespace Gondwana.Games.Spot;

internal class NewGameOptions
{
    internal int PlayerCount { get; set; }
    internal int BoardWidth { get; set; }
    internal int BoardHeight { get; set; }
    internal List<Player> Players { get; set; } = new();
}
