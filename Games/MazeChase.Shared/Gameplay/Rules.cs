namespace Gondwana.Games.MazeChase;

internal static class Rules
{
    internal const int StartingLives = 3;
    internal const int Dot = 10;
    internal const int Power = 50;
    internal const int FirstGhost = 200;
    internal const int LeaderboardSize = 10;
    internal const double Tick = 1d / 120;
    internal const double PlayerSpeed = 6.9;
    internal const double FruitSpeed = 3.2;
    internal const double FruitLifetime = 11;
    internal const double Warning = 1.8;
    internal const double Respawn = 2.75;
    internal const double Ready = 1.6;
    internal const double Defeat = 1.85;
    internal const double Clear = 1.7;
    internal const double GameOver = 2;
    internal const double Opening = 4.55;
    internal static readonly string[] Ghosts = ["blinky", "pinky", "inky", "clyde"];
    internal static readonly string[] Fruit = ["cherry", "orange", "berry"];
    internal static readonly int[] FruitPoints = [300, 500, 700];

    internal static double GhostSpeed(int level) => Math.Min(6.75, 4.6 + (level - 1) * 0.19);
    internal static double PowerSeconds(int level) => Math.Max(2.75, 7.5 - (level - 1) * 0.4);
    internal static double PursuitChance(int level) => Math.Min(0.98, 0.68 + (level - 1) * 0.035);
    internal static double ReleaseDelay(int level) => Math.Max(0.45, 1.55 - (level - 1) * 0.1);
    internal static double FruitDelay(int level, Random random) =>
        Math.Max(5, 13 - (level - 1) * 0.7) + random.NextDouble() * 7;
}

internal sealed class PlayerSession(Maze maze)
{
    internal long Score { get; private set; }
    internal int Lives { get; private set; } = Rules.StartingLives;
    internal int Level { get; private set; } = 1;
    internal long NextLife { get; private set; } = 10_000;
    internal HashSet<int> Remaining { get; } = new(maze.Pickups);

    internal int Award(int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        Score = checked(Score + points);
        int before = Lives;

        while (Score >= NextLife)
        {
            Lives++;
            NextLife += Math.Min(NextLife, 40_000L);
        }

        return Lives - before;
    }

    internal void LoseLife() => Lives--;

    internal void AdvanceLevel()
    {
        Level++;
        Remaining.UnionWith(maze.Pickups);
    }
}
