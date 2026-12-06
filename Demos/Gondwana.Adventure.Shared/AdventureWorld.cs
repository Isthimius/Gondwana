using System.Drawing;
using System.Numerics;

namespace Gondwana.Demos.Adventure;

/// <summary>Level-two kingdom topology and playfield geometry, expressed in logical pixels.</summary>
internal static class AdventureWorld
{
    internal const int Width = 960;
    internal const int Floor = 720;
    internal const int Height = Floor + 64;
    internal const int PlayerRadius = 10;
    internal const int BridgeHalfWidth = 36;
    internal const int BridgeHalfHeight = 160;
    internal const int GoldCastle = 17;
    internal const int GoldInterior = 18;
    internal const uint BackgroundColor = 0xffb0b0b0;
    internal static readonly RectangleF SecretWall = new(Width - 6, 0, 6, Floor);

    internal enum Direction { North, East, South, West }
    private enum ThinWall { None, Left, Right }

    internal sealed record Room(int Id, string Name, int North, int East, int South, int West,
        uint Color, RectangleF[] Geometry, bool Dark = false)
    {
        internal int Exit(Direction direction) => direction switch
        {
            Direction.North => North,
            Direction.East => East,
            Direction.South => South,
            _ => West
        };
    }

    // Geometric interpretation of the documented Atari playfields. Each row
    // describes forty horizontal cells; the end bands are half-height.
    // The movement routine uses Up, Right, Down, Left, despite the reversed labels in the room-table comments.
    // See the reference links in README.md. No original executable code is used.
    private static readonly string[] BelowCastle =
    [
        "################........################",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "########################################"
    ];

    private static readonly string[] HiddenPassage =
    [
        "########################################",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "################........################"
    ];

    private static readonly string[] SideCorridor =
    [
        "################........################",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "........................................",
        "################........################"
    ];

    private static readonly string[] EnclosedKeep =
    [
        "########################################",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "################........################"
    ];

    private static readonly string[] TwoExitKeep =
    [
        "################........################",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "################........################"
    ];

    private static readonly string[] Castle =
    [
        "###########.#.#.#......#.#.#.###########",
        "##........#######......#######........##",
        "##........####################........##",
        "##..........################..........##",
        "##..........######....######..........##",
        "##....................................##",
        "################........################"
    ];

    private static readonly string[] BlueNorth =
    [
        "################........################",
        "........##....##........##....##........",
        "####....##....####....####....##....####",
        "####....##....................##....####",
        "##################....##################",
        "......##........##....##........##......",
        "####..##..########....########..##..####"
    ];

    private static readonly string[] BlueWest =
    [
        "########################################",
        "........................................",
        "##########..################..##########",
        "####..............####..............####",
        "####..##########..####..##########..####",
        "......##......##..####..##......##......",
        "########..##..##..####..##..##..########"
    ];

    private static readonly string[] BlueSouth =
    [
        "########..##..##........##..##..########",
        "......##......##........##......##......",
        "####..##########........##########..####",
        "####................................####",
        "########........................########",
        "......##........................##......",
        "########################################"
    ];

    private static readonly string[] BlueCenter =
    [
        "####..##..########....########..##..####",
        "......##......####....####......##......",
        "############..####....####..############",
        "..........##..####....####..##..........",
        "####..##..##..####....####..##..##..####",
        "......##..##..##........##..##..##......",
        "########..##..##........##..##..########"
    ];

    private static readonly string[] BlueEntry =
    [
        "########..##..##..####..##..##..########",
        "......##..##..##........##..##..##......",
        "####..##..##..############..##..##..####",
        "......##..##................##..##......",
        "########..####################..########",
        "........................................",
        "################........################"
    ];

    private static readonly string[] DarkCenter =
    [
        "############..##..####..##..############",
        "..............##..####..##..............",
        "####......######..####..######......####",
        "..........##................##..........",
        "########..##..############..##..########",
        "......##..##..##........##..##..##......",
        "####..##..##..##..####..##..##..##..####"
    ];

    private static readonly string[] DarkEntry =
    [
        "################........################",
        "......##........................##......",
        "####..##....################....##..####",
        "......##..........####..........##......",
        "########..##......####......##..########",
        "..........##......####......##..........",
        "############..##..####..##..############"
    ];

    private static readonly string[] DarkSide =
    [
        "####..##..##..##..####..##..##..##..####",
        "......##......##..####..##......##......",
        "......##########..####..##########......",
        "..................####..................",
        "......########....####....########......",
        "......##..........####..........##......",
        "########################################"
    ];

    private static readonly string[] TopEntry =
    [
        "################........################",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "##....................................##",
        "########################################"
    ];

    private static readonly string[] BlackOne =
    [
        "########....################....########",
        "............##............##............",
        "##############............##############",
        "........................................",
        "##....############################....##",
        "......##........................##......",
        "########....################....########"
    ];

    private static readonly string[] BlackTwo =
    [
        "########################################",
        "..................##..................##",
        "################..##################..##",
        "..............##..................##....",
        "####....################....############",
        "........####......##........####......##",
        "##..##..####..##..####..##..####..##..##"
    ];

    private static readonly string[] BlackThree =
    [
        "########....################....########",
        "##..................##..................",
        "##....################....##############",
        "......##..................##............",
        "########....################....########",
        "##..........##......##..........##......",
        "########....################....########"
    ];

    private static readonly string[] BlackEntry =
    [
        "##..##..####..##..####..##..####..##..##",
        "....##........##..####..##........##....",
        "################........################",
        "........................................",
        "################........################",
        "........................................",
        "################........################"
    ];

    private static readonly string[] RedOne =
    [
        "########################################",
        "........................................",
        "################........################",
        "..............##........##..............",
        "############..##........##..############",
        "####......##..##..####..##..##......####",
        "####..##..######..####..######..##..####"
    ];

    private static readonly string[] RedNorth =
    [
        "########################################",
        "..................####..................",
        "################..####..################",
        "..............##..####..##..............",
        "####..##..####################..##..####",
        "####..##..##................##..##..####",
        "####..######..##........##..######..####"
    ];

    private static readonly string[] RedSouth =
    [
        "####..##..######..####..######..##..####",
        "####..##........................##..####",
        "####..##..####################..##..####",
        "......##..##................##..##......",
        "############................############",
        "........................................",
        "################........################"
    ];

    private static readonly string[] RedEntry =
    [
        "####..######..##........##..######..####",
        "####..........##........##..........####",
        "################........################",
        "......##........................##......",
        "####..##........................##..####",
        "......##........................##......",
        "################........################"
    ];

    internal static readonly Room[] Rooms =
    [
        new(1, "Olive passage", 8, 2, 15, 3, 0xff9ca864, BuildWalls(BelowCastle, ThinWall.Left)),
        new(2, "Green passage", 17, 3, 17, 1, 0xff84b468, BuildWalls(BelowCastle)),
        new(3, "Hidden passage", 6, 1, 10, 2, 0xffb89c58, BuildWalls(HiddenPassage, ThinWall.Right)),
        new(4, "Blue labyrinth north", 16, 5, 7, 6, 0xff505cc0, BuildWalls(BlueNorth)),
        new(5, "Blue labyrinth west", 29, 6, 8, 4, 0xff505cc0, BuildWalls(BlueWest)),
        new(6, "Blue labyrinth south", 7, 4, 3, 5, 0xff505cc0, BuildWalls(BlueSouth)),
        new(7, "Blue labyrinth center", 4, 8, 6, 8, 0xff505cc0, BuildWalls(BlueCenter)),
        new(8, "Blue labyrinth entrance", 5, 7, 1, 7, 0xff505cc0, BuildWalls(BlueEntry)),
        new(9, "Dark labyrinth center", 10, 10, 11, 10, 0xffb0b0b0, BuildWalls(DarkCenter, ThinWall.None), true),
        new(10, "Dark labyrinth entrance", 3, 9, 9, 9, 0xffb0b0b0, BuildWalls(DarkEntry, ThinWall.None), true),
        new(11, "Dark labyrinth side", 9, 12, 28, 13, 0xffb0b0b0, BuildWalls(DarkSide, ThinWall.None), true),
        new(12, "Eastern catacomb passage", 28, 13, 29, 11, 0xff6888cc, BuildWalls(SideCorridor, ThinWall.Right)),
        new(13, "White castle approach", 15, 11, 14, 12, 0xff68b494, BuildWalls(SideCorridor, ThinWall.Left)),
        new(14, "Magnet chamber", 13, 16, 15, 16, 0xff689cc0, BuildWalls(TopEntry)),
        new(15, "White castle", 14, 15, 13, 15, 0xffdcdcdc, BuildWalls(Castle)),
        new(16, "Black castle", 1, 28, 4, 28, 0xff000000, BuildWalls(Castle)),
        new(17, "Gold castle", 6, 3, 2, 1, 0xffd0d050, BuildWalls(Castle)),
        new(18, "Gold castle keep", 18, 18, 17, 18, 0xffd0d050, BuildWalls(EnclosedKeep)),
        new(19, "Black dungeon I", 21, 20, 21, 22, 0xffb0b0b0, BuildWalls(BlackOne, ThinWall.None), true),
        new(20, "Black dungeon II", 22, 21, 22, 19, 0xffb0b0b0, BuildWalls(BlackTwo, ThinWall.None), true),
        new(21, "Black dungeon III", 19, 22, 19, 20, 0xffb0b0b0, BuildWalls(BlackThree, ThinWall.None), true),
        new(22, "Black dungeon entrance", 20, 19, 27, 21, 0xffb0b0b0, BuildWalls(BlackEntry, ThinWall.None), true),
        new(23, "Red dungeon I", 25, 24, 25, 24, 0xffc06848, BuildWalls(RedOne)),
        new(24, "Red dungeon north", 26, 23, 26, 23, 0xffc06848, BuildWalls(RedNorth)),
        new(25, "Red dungeon south", 23, 26, 23, 26, 0xffc06848, BuildWalls(RedSouth)),
        new(26, "White castle keep", 24, 25, 15, 25, 0xffc06848, BuildWalls(RedEntry)),
        new(27, "Black castle keep", 22, 22, 16, 22, 0xffc06848, BuildWalls(TwoExitKeep)),
        new(28, "Purple chamber", 29, 7, 12, 8, 0xff8c58b8, BuildWalls(EnclosedKeep)),
        new(29, "Southern approach", 12, 1, 16, 3, 0xffc06848, BuildWalls(TopEntry)),
        new(30, "Secret chamber", 6, 1, 6, 3, 0xff8c58b8, BuildWalls(BelowCastle))
    ];

    // Room geometry is fixed, so resolve the bat's fallback destination only once per room.
    // Preserve FindOpenPosition's default collision rules, including the closed secret wall.
    private static readonly Vector2[] BatDefaultDestinations = Rooms
        .Select(room => FindOpenPosition(room.Id, new Vector2(480, 360)))
        .ToArray();

    internal static Room GetRoom(int id) => Rooms[id - 1];

    internal static Vector2 GetBatDefaultDestination(int room) => BatDefaultDestinations[room - 1];

    internal static bool IsCastle(int room) => room is 15 or 16 or 17;

    internal static int Interior(int room) => room switch
    {
        15 => 26,
        16 => 27,
        17 => 18,
        _ => 0
    };

    internal static int Exterior(int room) => room switch
    {
        26 => 15,
        27 => 16,
        18 => 17,
        _ => 0
    };

    // The castle shape has a central doorway in its lower facade.
    internal static readonly RectangleF Gate = new(Width / 2f - 48, 498, 96, 42);
    internal static Vector2 CastleApproach => new(Width / 2f, 590);
    internal static Vector2 KeepEntry => new(Width / 2f, Floor - 25);

    // Convert the original 160-column, 104-line playfield coordinates (Y increases upward)
    // into our logical coordinates, snapping to clear floor only when necessary.
    internal static Vector2 OriginalPosition(int room, int x, int y, float radius = PlayerRadius)
        => FindOpenPosition(room, new Vector2(x * Width / 160f, (104 - y) * Floor / 104f), radius);

    private static RectangleF[] BuildWalls(string[] rows, ThinWall thin = ThinWall.None)
    {
        const int cellWidth = Width / 40;
        int[] edges = [0, 60, 180, 300, 420, 540, 660, Floor];
        var walls = new List<RectangleF>();

        for (int y = 0; y < rows.Length; y++)
        {
            int x = 0;

            while (x < 40)
            {
                if (rows[y][x] != '#')
                {
                    x++;
                    continue;
                }

                int start = x;

                while (x < 40 && rows[y][x] == '#')
                    x++;

                walls.Add(new RectangleF(start * cellWidth, edges[y],
                    (x - start) * cellWidth, edges[y + 1] - edges[y]));
            }
        }

        if (thin == ThinWall.Left)
            walls.Add(new RectangleF(0, 0, 6, Floor));
        else if (thin == ThinWall.Right)
            walls.Add(SecretWall);

        return walls.ToArray();
    }

    internal static IEnumerable<RectangleF> Walls(Room room, bool secretOpen = false)
    {
        foreach (RectangleF wall in room.Geometry)
        {
            if (room.Id == 3 && secretOpen && wall == SecretWall)
                continue;

            yield return wall;
        }
    }

    internal static bool IsWithin(Vector2 position, RectangleF rectangle, float radius = PlayerRadius)
        => rectangle.IntersectsWith(new RectangleF(position.X - radius, position.Y - radius, radius * 2, radius * 2));

    internal static bool IsBlocked(int room, Vector2 position, bool secretOpen = false, float radius = PlayerRadius)
        => Walls(GetRoom(room), secretOpen).Any(wall => IsWithin(position, wall, radius));

    // A bridge covers a vertical stretch of interior wall. It is never an
    // alternate exit through the screen edge, including a thin secret wall.
    internal static bool IsBridgePassage(Vector2 bridgeCenter, Vector2 position)
        => position.X > PlayerRadius && position.X < Width - PlayerRadius &&
           position.Y > PlayerRadius && position.Y < Floor - PlayerRadius &&
           MathF.Abs(position.X - bridgeCenter.X) <= BridgeHalfWidth - PlayerRadius &&
           MathF.Abs(position.Y - bridgeCenter.Y) <= BridgeHalfHeight - PlayerRadius;

    // Choose an open floor position for actors/items rather than embedding them
    // in walls when a room layout or randomized placement changes.
    internal static Vector2 FindOpenPosition(int room, Vector2 preferred, float radius = PlayerRadius)
    {
        preferred = Vector2.Clamp(preferred, new Vector2(radius + 1), new Vector2(Width - radius - 1, Floor - radius - 1));

        if (!IsBlocked(room, preferred, radius: radius))
            return preferred;

        Vector2 best = preferred;
        float distance = float.PositiveInfinity;

        for (int y = 18; y < Floor - radius; y += 12)
        {
            for (int x = 18; x < Width - radius; x += 12)
            {
                var candidate = new Vector2(x, y);
                float d = Vector2.DistanceSquared(preferred, candidate);

                if (d >= distance || IsBlocked(room, candidate, radius: radius))
                    continue;

                best = candidate;
                distance = d;
            }
        }

        return best;
    }
}
