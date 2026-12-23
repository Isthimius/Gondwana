using System.Numerics;

namespace Gondwana.Games.MazeChase;

/// <summary>Fractional tile motion with exact center arrivals and immediate reversals.</summary>
internal sealed class Walker(string name, int start)
{
    private double _fraction;
    internal string Name { get; } = name;
    internal int Cell { get; private set; } = start;
    internal int Destination { get; private set; } = start;
    internal Heading Direction { get; private set; }
    internal double Waiting { get; set; }
    internal bool Moving => Cell != Destination;

    internal Vector2 Position
    {
        get
        {
            var from = Maze.Position(Cell);
            var delta = Maze.Position(Destination) - from;

            if (Math.Abs(delta.X) > 1)
                delta.X = -Math.Sign(delta.X);

            var result = from + delta * (float)_fraction;

            if (result.X < -0.5f)
                result.X += Maze.Width;
            else if (result.X > Maze.Width - 0.5f)
                result.X -= Maze.Width;

            return result;
        }
    }

    internal static Heading Opposite(Heading value) => value switch
    {
        Heading.Left => Heading.Right,
        Heading.Right => Heading.Left,
        Heading.Down => Heading.Up,
        Heading.Up => Heading.Down,
        _ => Heading.None
    };

    internal void Reverse()
    {
        if (!Moving)
            return;

        (Cell, Destination) = (Destination, Cell);
        _fraction = 1 - _fraction;
        Direction = Opposite(Direction);
    }

    internal void Leave(Maze maze, Heading direction)
    {
        int next = maze.Step(Cell, direction);

        if (next < 0)
        {
            _fraction = 0;
            return;
        }

        Destination = next;
        Direction = direction;
    }

    internal bool Advance(double distance)
    {
        if (!Moving)
            return false;

        _fraction += distance;

        if (_fraction < 1)
            return false;

        _fraction -= 1;
        Cell = Destination;
        return true;
    }
}
