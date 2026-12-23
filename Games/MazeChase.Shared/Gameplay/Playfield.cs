using System.Numerics;

namespace Gondwana.Games.MazeChase;

/// <summary>A life on one player's board. Losing it discards temporary effects, never the board.</summary>
internal sealed class Playfield
{
    private readonly Maze _maze;
    private readonly Random _random;
    private readonly Pursuit _routes;
    private readonly Action<string> _sound;
    private readonly PlayerSession _player;
    private double _fruitClock;
    private double _elapsed;
    private int _combo;
    private Heading _queued;

    internal Walker Hero { get; }
    internal Walker[] Enemies { get; }
    internal Walker? Fruit { get; private set; }
    internal int Variety { get; private set; }
    internal double PowerLeft { get; private set; }
    internal double PopupLeft { get; private set; }
    internal string Popup { get; private set; } = "";
    internal Vector2 PopupAt { get; private set; }
    internal double ExtraLifeLeft { get; private set; }
    internal bool Dead { get; private set; }
    internal bool Cleared => _player.Remaining.Count == 0;

    internal Playfield(Maze maze, PlayerSession player, Random random, Action<string> sound)
    {
        _maze = maze;
        _player = player;
        _routes = new Pursuit(maze, random);
        _random = random;
        _sound = sound;
        Hero = new Walker("player", maze.Starts["player"]);
        Enemies = Rules.Ghosts.Select((name, i) => new Walker(name, maze.Starts[name])
        {
            Waiting = i * Rules.ReleaseDelay(player.Level)
        }).ToArray();
        _fruitClock = Rules.FruitDelay(player.Level, random);
    }

    internal void Steer(Heading heading)
    {
        if (Hero.Moving && heading == Walker.Opposite(Hero.Direction))
        {
            Hero.Reverse();
            _queued = Heading.None;
        }
        else
            _queued = heading;
    }

    internal void Tick()
    {
        _elapsed += Rules.Tick;
        PopupLeft -= Rules.Tick;
        ExtraLifeLeft -= Rules.Tick;
        double priorPower = PowerLeft;
        PowerLeft = Math.Max(0, PowerLeft - Rules.Tick);

        if (priorPower > Rules.Warning && PowerLeft <= Rules.Warning)
            _sound("warning");

        if (!Hero.Moving)
        {
            if (_maze.Step(Hero.Cell, _queued) >= 0)
            {
                Hero.Leave(_maze, _queued);
                _queued = Heading.None;
            }
            else
                Hero.Leave(_maze, Hero.Direction);
        }

        if (Hero.Advance(Rules.PlayerSpeed * Rules.Tick))
            Collect();

        if (Cleared)
            return;

        UpdateFruit();

        for (int i = 0; i < Enemies.Length; i++)
        {
            var ghost = Enemies[i];

            if (ghost.Waiting > 0)
            {
                ghost.Waiting -= Rules.Tick;
                continue;
            }

            if (!ghost.Moving)
                ghost.Leave(_maze, _routes.Choose(ghost, Hero, i, _player.Level, PowerLeft > 0, _elapsed));

            double speed = Rules.GhostSpeed(_player.Level);
            ghost.Advance((PowerLeft > 0 ? speed * 0.55 : speed) * Rules.Tick);

            if (!_maze.Overlaps(Hero, ghost))
                continue;

            if (PowerLeft <= 0)
            {
                Dead = true;
                return;
            }

            Enemies[i] = new Walker(ghost.Name, _maze.Starts[ghost.Name]) { Waiting = Rules.Respawn };
            Reward(Rules.FirstGhost << Math.Min(3, _combo++), "eat", true);
        }
    }

    private void Collect()
    {
        if (!_player.Remaining.Remove(Hero.Cell))
            return;

        if (_maze.Cells[Hero.Cell] == Cell.Power)
        {
            PowerLeft = Rules.PowerSeconds(_player.Level);
            _combo = 0;

            foreach (var ghost in Enemies)
                ghost.Reverse();

            Reward(Rules.Power);
        }
        else
            Reward(Rules.Dot, "pacman_move");
    }

    private void Reward(int points, string? sound = null, bool popup = false)
    {
        int lives = _player.Award(points);

        if (sound is not null)
            _sound(sound);

        if (lives != 0)
        {
            ExtraLifeLeft = 1.5;
            _sound("extra");
        }

        if (popup)
        {
            Popup = "+" + points;
            PopupAt = Hero.Position;
            PopupLeft = 0.9;
        }
    }

    internal void UpdateFruit()
    {
        _fruitClock -= Rules.Tick;

        if (Fruit is null && _fruitClock <= 0)
        {
            var choices = _maze.Reachable.Where(i => _maze.Distance(i, Hero.Cell) >= 5).ToArray();

            if (choices.Length == 0)
            {
                _fruitClock = Rules.FruitDelay(_player.Level, _random);
                return;
            }

            Fruit = new Walker("fruit", choices[_random.Next(choices.Length)]);
            Variety = _random.Next(Rules.Fruit.Length);
            _fruitClock = Rules.FruitLifetime;
        }

        if (Fruit is null)
            return;

        if (!Fruit.Moving)
            Fruit.Leave(_maze, _routes.Choose(Fruit, Hero, -1, _player.Level, false, _elapsed));

        Fruit.Advance(Rules.FruitSpeed * Rules.Tick);

        if (_maze.Overlaps(Hero, Fruit))
        {
            Reward(Rules.FruitPoints[Variety], "fruit", true);
            _fruitClock = 0;
        }

        if (_fruitClock <= 0)
        {
            Fruit = null;
            _fruitClock = Rules.FruitDelay(_player.Level, _random);
        }
    }
}
