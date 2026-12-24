namespace Gondwana.Games.MazeChase;

internal enum Screen { Splash, Title, Ready, Playing, Paused, ConfirmExit, Defeated, Cleared, GameOver, Initials, Scores }

internal sealed class ArcadeGame
{
    private readonly Maze _maze;
    private readonly Random _random;
    private readonly Action<string> _sound;
    private readonly Queue<int> _candidates = [];
    private Screen _resume;
    private Screen _cancel;
    private double _remainder;
    private double _delay;

    internal Screen Mode { get; private set; } = Screen.Splash;
    internal double Seconds { get; private set; }
    internal PlayerSession[] Players { get; private set; } = [];
    internal int Active { get; private set; }
    internal PlayerSession Current => Players[Active];
    internal Playfield Field { get; private set; } = null!;
    internal Leaderboard Scores { get; }
    internal bool Muted { get; private set; }
    internal bool PowerSoundActive => !Muted && Mode == Screen.Playing && Field.PowerLeft > 0;
    internal int Selection { get; private set; } = 1;
    internal string Initials { get; private set; } = "";
    internal long Best => Players.Aggregate(Scores.Best, (best, player) => Math.Max(best, player.Score));

    internal ArcadeGame(Maze maze, Leaderboard scores, Random random, Action<string> sound)
    {
        _maze = maze;
        Scores = scores;
        _random = random;
        _sound = sound;
    }

    private void Sound(string key)
    {
        if (!Muted)
            _sound(key);
    }

    internal void Title()
    {
        Mode = Screen.Title;
        Selection = 1;
        Players = [];
        Active = 0;
        _candidates.Clear();
    }

    internal void Start(int count)
    {
        Players = Enumerable.Range(0, count).Select(_ => new PlayerSession(_maze)).ToArray();
        Active = 0;
        _candidates.Clear();
        Ready(true);
    }

    private void Ready(bool opening = false)
    {
        Field = new Playfield(_maze, Current, _random, Sound);
        Mode = Screen.Ready;
        _delay = opening ? Rules.Opening : Rules.Ready;
        Sound(opening ? "pacman_start" : "ready");
    }

    internal void Pause()
    {
        if (Mode is Screen.Ready or Screen.Playing or Screen.Defeated or Screen.Cleared)
        {
            _resume = Mode;
            Mode = Screen.Paused;
        }
        else if (Mode == Screen.ConfirmExit && _cancel != Screen.Paused)
        {
            _resume = _cancel;
            _cancel = Screen.Paused;
        }
    }

    internal void Key(char key)
    {
        if (Mode == Screen.Splash)
            return;

        if (Mode == Screen.Initials)
        {
            if (key is >= 'A' and <= 'Z' && Initials.Length < 3)
                Initials += key;
            else if (key == '\b' && Initials.Length > 0)
                Initials = Initials[..^1];
            else if (key == '\r')
            {
                Scores.Add(Initials.PadRight(3, 'A'), Current.Score, Current.Level);
                NextCandidate();
            }

            return;
        }

        if (key == 'M')
        {
            Muted = !Muted;
            return;
        }

        if (Mode == Screen.Title)
        {
            if (key is '1' or '2' or '\r')
                Start(key == '\r' ? Selection : key - '0');
            else if (key is 'W' or 'S' or '^' or 'v')
                Selection = 3 - Selection;
            else if (key == 'H')
                ShowScores();

            return;
        }

        if (Mode == Screen.Scores)
        {
            if (key is '\r' or '\u001b')
                Title();

            return;
        }

        if (Mode == Screen.ConfirmExit)
        {
            if (key == '\r')
                Title();
            else if (key == '\u001b')
                Mode = _cancel;

            return;
        }

        if (Mode is not (Screen.Ready or Screen.Playing or Screen.Paused))
            return;

        if (key == '\u001b')
        {
            _cancel = Mode;
            Mode = Screen.ConfirmExit;
        }
        else if (key == 'P')
        {
            if (Mode == Screen.Paused)
                Mode = _resume;
            else
                Pause();
        }
        else if (Mode != Screen.Paused)
        {
            var heading = key switch
            {
                'A' or '<' => Heading.Left,
                'D' or '>' => Heading.Right,
                'W' or '^' => Heading.Up,
                'S' or 'v' => Heading.Down,
                _ => Heading.None
            };

            if (heading != Heading.None)
                Field.Steer(heading);
        }
    }

    internal void Advance(double seconds)
    {
        if (Mode is Screen.Paused or Screen.ConfirmExit)
            return;

        Seconds += seconds;
        _remainder += seconds;

        while (_remainder >= Rules.Tick)
        {
            _remainder -= Rules.Tick;
            Tick();
        }
    }

    private void Tick()
    {
        if (Mode == Screen.Playing)
        {
            Field.Tick();

            if (Field.Dead)
            {
                Current.LoseLife();
                Mode = Screen.Defeated;
                _delay = Rules.Defeat;
                Sound("pacman_death");
            }
            else if (Field.Cleared)
            {
                Mode = Screen.Cleared;
                _delay = Rules.Clear;
                Sound("clear");
            }

            return;
        }

        if (Mode is Screen.Title or Screen.Splash or Screen.Initials)
            return;

        _delay -= Rules.Tick;

        if (_delay > 0)
            return;

        switch (Mode)
        {
            case Screen.Ready:
                Mode = Screen.Playing;
                break;
            case Screen.Defeated:
                SwitchTurn();
                break;
            case Screen.Cleared:
                Current.AdvanceLevel();
                Ready();
                break;
            case Screen.GameOver:
                NextCandidate();
                break;
            case Screen.Scores:
                Title();
                break;
        }
    }

    private void SwitchTurn()
    {
        for (int i = 1; i <= Players.Length; i++)
        {
            int next = (Active + i) % Players.Length;

            if (Players[next].Lives > 0)
            {
                Active = next;
                Ready();
                return;
            }
        }

        Mode = Screen.GameOver;
        _delay = Rules.GameOver;
        Sound("over");

        foreach (int index in Enumerable.Range(0, Players.Length).OrderByDescending(i => Players[i].Score))
            _candidates.Enqueue(index);
    }

    private void NextCandidate()
    {
        while (_candidates.TryDequeue(out int index))
        {
            if (!Scores.Qualifies(Players[index].Score))
                continue;

            Active = index;
            Initials = "";
            Mode = Screen.Initials;
            Sound("record");
            return;
        }

        ShowScores();
    }

    private void ShowScores()
    {
        Mode = Screen.Scores;
        _delay = 12;
    }
}
