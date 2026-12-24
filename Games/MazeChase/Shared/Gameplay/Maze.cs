using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Sprites;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;

namespace Gondwana.Games.MazeChase;

internal enum Heading { None, Left, Right, Up, Down }
internal enum Cell { Open, Wall, Dot, Power }

/// <summary>Navigation and scoring share the same cells that Studio paints in maze.gscn.</summary>
internal sealed class Maze
{
    internal const int Width = 28;
    internal const int Height = 31;
    internal const int Pixels = 32;
    internal static readonly Heading[] Directions = [Heading.Left, Heading.Right, Heading.Up, Heading.Down];

    private readonly int[,] _exits = new int[Width * Height, 5];
    private readonly Dictionary<int, int[]> _distances = [];
    private readonly Dictionary<string, Contact> _contacts;
    internal Cell[] Cells { get; }
    internal int[] Pickups { get; }
    internal int[] Reachable { get; }
    internal Dictionary<string, int> Starts { get; }

    internal Maze(Cell[] cells, Dictionary<string, int> starts, Dictionary<string, Contact> contacts)
    {
        Cells = cells;
        Starts = starts;
        _contacts = contacts;

        for (int i = 0; i < cells.Length; i++)
        {
            foreach (var direction in Directions)
            {
                int x = i % Width;
                int y = i / Width;
                int next = direction switch
                {
                    Heading.Left => y * Width + (x + Width - 1) % Width,
                    Heading.Right => y * Width + (x + 1) % Width,
                    Heading.Up => i - Width,
                    _ => i + Width
                };

                _exits[i, (int)direction] = (uint)next < cells.Length && cells[next] != Cell.Wall ? next : -1;
            }
        }

        var distance = Distances(starts["player"]);
        Reachable = Enumerable.Range(0, cells.Length).Where(i => distance[i] < int.MaxValue).ToArray();
        Pickups = Enumerable.Range(0, cells.Length).Where(i => cells[i] is Cell.Power or Cell.Dot).ToArray();

        if (Pickups.Length == 0 || Pickups.Any(i => distance[i] == int.MaxValue) ||
            starts.Values.Any(i => cells[i] == Cell.Wall || distance[i] == int.MaxValue))
            throw new InvalidDataException("Check the maze for isolated pickups or blocked starting positions.");
    }

    internal static Maze Read(SceneLayer layer, IReadOnlyDictionary<string, Sprite> actors)
    {
        if (layer.GridColumnCount != Width || layer.GridRowCount != Height ||
            layer.TileWidth != Pixels || layer.TileHeight != Pixels)
            throw new InvalidDataException("The maze needs a 28 by 31 grid of 32 pixel tiles.");

        var cells = new Cell[Width * Height];

        for (int i = 0; i < cells.Length; i++)
        {
            var tile = layer[i % Width, i / Width]!;
            var frame = tile.CurrentFrame;
            cells[i] = frame.Tilesheet?.Name switch
            {
                "level.tileset.0" => Cell.Wall,
                "arcade" when frame.XTile == 0 => Cell.Dot,
                "arcade" when frame.XTile == 1 => Cell.Power,
                _ => Cell.Open
            };
        }

        Dictionary<string, int> starts = [];
        Dictionary<string, Contact> contacts = [];

        string[] names = ["player", .. Rules.Ghosts, "fruit"];

        foreach (string name in names)
        {
            var sprite = actors[name];
            var position = sprite.GetPosition();

            if (position.X < 0 || position.X >= Width || position.Y < 0 || position.Y >= Height)
                throw new InvalidDataException($"Move {name} onto the maze grid.");

            starts.Add(name, (int)position.X + Width * (int)position.Y);
            var collider = sprite.Collider ?? throw new InvalidDataException($"Missing collider on {name}.");
            var anchor = Point.Round(layer.GridToWorldPx(new(position.X, position.Y)));
            var bounds = sprite.CollisionArea;
            bounds.Offset(-anchor.X, -anchor.Y);
            contacts.Add(name, new Contact(collider.CollisionGroup, collider.CollidesWith, bounds));
        }

        return new Maze(cells, starts, contacts);
    }

    internal int Step(int from, Heading direction) => direction == Heading.None ? -1 : _exits[from, (int)direction];
    internal int Distance(int from, int to) => Distances(to)[from];
    internal static Vector2 Position(int cell) => new(cell % Width, cell / Width);

    // Distances are computed once per target. Every walker uses the same tunnel edges.
    private int[] Distances(int target)
    {
        if (_distances.TryGetValue(target, out var previous))
            return previous;

        int[] values = new int[Cells.Length];
        Array.Fill(values, int.MaxValue);
        values[target] = 0;
        Queue<int> pending = new();
        pending.Enqueue(target);

        while (pending.TryDequeue(out int current))
        {
            foreach (var direction in Directions)
            {
                int next = Step(current, direction);

                if (next < 0 || values[next] != int.MaxValue)
                    continue;

                values[next] = values[current] + 1;
                pending.Enqueue(next);
            }
        }

        _distances.Add(target, values);
        return values;
    }

    internal bool Overlaps(Walker player, Walker other)
    {
        var hero = _contacts["player"];
        var target = _contacts[other.Name];

        if (hero.Empty || target.Empty || (hero.Mask & target.Group) == 0 || (target.Mask & hero.Group) == 0)
            return false;

        var offset = other.Position - player.Position;

        if (Math.Abs(offset.X) > Width / 2f)
            offset.X -= Math.Sign(offset.X) * Width;

        return hero.At(player.Position).Intersects(target.At(player.Position + offset));
    }

    // Keep the full authored bounds relative to the grid anchor. Insets, alignment
    // and nudges can place the collider off center even on a square tile.
    internal readonly record struct Contact(int Group, int Mask, Rectangle Bounds)
    {
        internal bool Empty => Bounds.Width <= 0 || Bounds.Height <= 0;

        internal Aabb At(Vector2 position)
        {
            var origin = position * Pixels;
            return new Aabb(origin.X + Bounds.Left, origin.Y + Bounds.Top,
                origin.X + Bounds.Right, origin.Y + Bounds.Bottom);
        }
    }
}
