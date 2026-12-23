namespace Gondwana.Games.MazeChase;

/// <summary>One route selector serves pursuit, interception, patrol, flight and wandering fruit.</summary>
internal sealed class Pursuit(Maze maze, Random random)
{
    internal Heading Choose(Walker actor, Walker player, int index, int level, bool frightened, double elapsed)
    {
        Span<Heading> options = stackalloc Heading[4];
        int count = 0;

        foreach (var heading in Maze.Directions)
        {
            if (heading != Walker.Opposite(actor.Direction) && maze.Step(actor.Cell, heading) >= 0)
                options[count++] = heading;
        }

        if (count == 0)
            return Walker.Opposite(actor.Direction);

        if (count == 1 || index < 0)
            return options[random.Next(count)];

        bool wander = index == 3 && maze.Distance(actor.Cell, player.Cell) > 7;

        if (!frightened && (wander || random.NextDouble() > Rules.PursuitChance(level)))
            return options[random.Next(count)];

        int target = player.Cell;

        if (!frightened && index == 1)
        {
            for (int i = 0; i < 4 && maze.Step(target, player.Direction) >= 0; i++)
                target = maze.Step(target, player.Direction);
        }
        else if (!frightened && index == 2 && elapsed % 14 < 8)
        {
            int corner = (int)(elapsed / 3) % 4;
            int x = corner is 0 or 3 ? 1 : Maze.Width - 2;
            int y = corner < 2 ? 1 : Maze.Height - 2;
            int waypoint = x + y * Maze.Width;

            if (maze.Distance(actor.Cell, waypoint) != int.MaxValue)
                target = waypoint;
        }

        var choice = options[0];
        int best = int.MinValue;

        foreach (var option in options[..count])
        {
            int distance = maze.Distance(maze.Step(actor.Cell, option), target);
            int value = frightened ? distance : -distance;

            if (value > best)
            {
                choice = option;
                best = value;
            }
        }

        return choice;
    }
}
