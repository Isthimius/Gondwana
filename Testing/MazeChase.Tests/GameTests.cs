using Gondwana.Games.MazeChase;

namespace Gondwana.Games.MazeChase.Tests;

public sealed class GameTests
{
    [Theory]
    [InlineData(9_999, 0)]
    [InlineData(10_000, 1)]
    [InlineData(19_999, 1)]
    [InlineData(20_000, 2)]
    [InlineData(39_999, 2)]
    [InlineData(40_000, 3)]
    [InlineData(79_999, 3)]
    [InlineData(80_000, 4)]
    [InlineData(119_999, 4)]
    [InlineData(120_000, 5)]
    [InlineData(160_000, 6)]
    [InlineData(200_000, 7)]
    [InlineData(240_001, 8)]
    public void AllCrossedThresholdsPayOnceAcrossLevels(int points, int awards)
    {
        var player = new PlayerSession(Board());
        Assert.Equal(3, player.Lives);
        Assert.Equal(awards, player.Award(points));
        Assert.Equal(points, player.Score);
        player.AdvanceLevel();
        Assert.Equal(0, player.Award(0));
        Assert.Equal(3 + awards, player.Lives);
    }

    [Fact]
    public void TurnsRetainEachPlayersBoardAndSkipEliminatedPlayers()
    {
        var game = NewGame(Board(ghostCell: 31));
        game.Start(2);
        Assert.Equal(0, game.Active);
        Assert.Equal(3, game.Current.Lives);
        game.Current.Award(10_000);
        game.Current.Remaining.Remove(30);
        game.Current.AdvanceLevel();
        game.Current.Remaining.Remove(30);
        game.Advance(Rules.Opening + 0.6);
        Assert.Equal(Screen.Defeated, game.Mode);
        game.Advance(Rules.Defeat);
        Assert.Equal(1, game.Active);
        Assert.Equal(0, game.Current.Score);
        Assert.Equal(1, game.Current.Level);
        Assert.Contains(30, game.Current.Remaining);
        Assert.Equal(10_000, game.Current.NextLife);
        game.Current.LoseLife();
        game.Current.LoseLife();
        game.Advance(Rules.Ready + Rules.Defeat + 0.75);
        Assert.Equal(0, game.Active);
        Assert.Equal(0, game.Players[1].Lives);
        Assert.Equal(3, game.Current.Lives);
        Assert.Equal(2, game.Current.Level);
        Assert.Equal(20_000, game.Current.NextLife);
        Assert.DoesNotContain(30, game.Current.Remaining);
        game.Advance(Rules.Ready + Rules.Defeat + 0.75);
        Assert.Equal(0, game.Active);
        Assert.Equal(2, game.Current.Lives);
        game.Advance(7.5);
        Assert.Equal(Screen.GameOver, game.Mode);
        game.Advance(Rules.GameOver);
        Assert.Equal(Screen.Initials, game.Mode);
        game.Key('M');
        game.Key('A');
        game.Key('X');
        game.Key('\r');
        Assert.Equal("MAX", Assert.Single(game.Scores.Entries).Initials);
        game.Start(1);
        Assert.Equal(3, game.Current.Lives);
        Assert.Equal(10_000, game.Current.NextLife);
    }

    [Fact]
    public void CollectingLastDotContinuesTheSamePlayerAndResetsPickups()
    {
        var game = NewGame(Board());
        game.Start(2);
        game.Current.Remaining.IntersectWith([30]);
        game.Key('>');
        game.Advance(Rules.Opening + 0.25);
        Assert.Equal(Screen.Cleared, game.Mode);
        Assert.Equal(Rules.Dot, game.Current.Score);
        game.Advance(Rules.Clear);
        Assert.Equal(Screen.Ready, game.Mode);
        Assert.Equal(0, game.Active);
        Assert.Equal(2, game.Current.Level);
        Assert.Equal(2, game.Current.Remaining.Count);
        Assert.Equal(1, game.Players[1].Level);
    }

    [Fact]
    public void FocusAndConfirmationFreezeTheClockUntilResume()
    {
        var game = NewGame(Board());
        game.Start(1);
        game.Advance(Rules.Opening + 0.05);
        game.Key('D');
        game.Advance(0.07);
        var position = game.Field.Hero.Position;
        game.Pause();
        game.Advance(10);
        game.Key('\u001b');
        Assert.Equal(Screen.ConfirmExit, game.Mode);
        game.Advance(10);
        game.Key('\u001b');
        Assert.Equal(Screen.Paused, game.Mode);
        Assert.Equal(position, game.Field.Hero.Position);
        game.Key('P');
        game.Advance(0.03);
        Assert.NotEqual(position, game.Field.Hero.Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusLossFreezesTheCountdownToTheNextTurnOrLevel(bool clear)
    {
        var game = NewGame(Board(ghostCell: clear ? 52 : 31));
        game.Start(2);

        if (clear)
        {
            game.Current.Remaining.IntersectWith([30]);
            game.Key('>');
        }

        game.Advance(Rules.Opening + 0.6);
        var transition = clear ? Screen.Cleared : Screen.Defeated;
        Assert.Equal(transition, game.Mode);
        game.Pause();
        game.Advance(10);
        Assert.Equal(Screen.Paused, game.Mode);
        Assert.Equal(0, game.Active);
        Assert.Equal(1, game.Current.Level);
        game.Key('P');
        Assert.Equal(transition, game.Mode);
        game.Advance(clear ? Rules.Clear : Rules.Defeat);
        Assert.Equal(Screen.Ready, game.Mode);
        Assert.Equal(clear ? 0 : 1, game.Active);
        Assert.Equal(clear ? 2 : 1, game.Current.Level);
    }

    [Fact]
    public void ContactPreservesOffCenterBoundsWhileMoving()
    {
        var board = Board(player: new Maze.Contact(1, 1, new(12, 0, 20, 32)));
        var hero = new Walker("player", 29);
        var ghost = new Walker("blinky", 30);
        ghost.Leave(board, Heading.Left);
        ghost.Advance(0.25);
        Assert.True(board.Overlaps(hero, ghost));
        ghost.Reverse();
        ghost.Advance(0.15);
        Assert.False(board.Overlaps(hero, ghost));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    public void EmptyContactsCannotHitAnActor(int width, int height)
    {
        var board = Board(player: new Maze.Contact(1, 1, new(14, 14, width, height)));
        var hero = new Walker("player", 29);
        var fruit = new Walker("fruit", 29);
        Assert.False(board.Overlaps(hero, fruit));
    }

    [Fact]
    public void PowerExpiresAndWarnsExactlyOnce()
    {
        List<string> sounds = [];
        var board = Board(power: true);
        var field = new Playfield(board, new PlayerSession(board), new Random(42), sounds.Add);

        foreach (var enemy in field.Enemies)
            enemy.Waiting = 100;

        field.Steer(Heading.Right);

        for (int i = 0; i < 20; i++)
            field.Tick();

        Assert.True(field.PowerLeft > 0);
        field.Steer(Heading.Left);

        for (int i = 0; i < 1000; i++)
            field.Tick();

        Assert.Equal(0, field.PowerLeft);
        Assert.Single(sounds, x => x == "warning");
        Assert.DoesNotContain("pacman_scatter", sounds);
    }

    [Fact]
    public void PowerSoundFollowsPlayThroughPauseMuteWarningAndExpiry()
    {
        var game = NewGame(Board(power: true));
        Assert.False(game.PowerSoundActive);
        game.Start(1);

        foreach (var enemy in game.Field.Enemies)
            enemy.Waiting = 100;

        game.Key('>');
        game.Advance(Rules.Opening + 0.2);
        Assert.True(game.PowerSoundActive);
        game.Key('<');
        game.Pause();
        Assert.False(game.PowerSoundActive);
        game.Advance(10);
        game.Key('P');
        Assert.True(game.PowerSoundActive);
        game.Key('M');
        Assert.False(game.PowerSoundActive);
        game.Key('M');
        Assert.True(game.PowerSoundActive);
        game.Advance(game.Field.PowerLeft - Rules.Warning / 2);
        Assert.True(game.PowerSoundActive);
        game.Advance(game.Field.PowerLeft + Rules.Tick);
        Assert.Equal(Screen.Playing, game.Mode);
        Assert.False(game.PowerSoundActive);
    }

    [Fact]
    public void ClearingTheBoardStopsPowerSoundWithTimeRemaining()
    {
        var game = NewGame(Board(power: true));
        game.Start(1);
        game.Key('>');
        game.Advance(Rules.Opening + 0.2);
        Assert.True(game.PowerSoundActive);
        game.Advance(3);
        Assert.Equal(Screen.Cleared, game.Mode);
        Assert.True(game.Field.PowerLeft > 0);
        Assert.False(game.PowerSoundActive);
    }

    [Fact]
    public void SeededFruitSpawnsNavigatesAndExpiresOnTheConnectedBoard()
    {
        var board = Board();
        var fields = Enumerable.Range(0, 2).Select(_ =>
            new Playfield(board, new PlayerSession(board), new Random(17), _ => { })).ToArray();
        HashSet<int> visited = [];
        bool expired = false;

        for (int i = 0; i < 4000; i++)
        {
            foreach (var field in fields)
                field.UpdateFruit();

            Assert.Equal(fields[0].Fruit?.Position, fields[1].Fruit?.Position);

            if (fields[0].Fruit is { } fruit)
            {
                Assert.Contains(fruit.Cell, board.Reachable);
                Assert.Contains(fruit.Destination, board.Reachable);
                visited.Add(fruit.Cell);
            }
            else if (visited.Count > 0)
                expired = true;
        }

        Assert.True(visited.Count > 3);
        Assert.True(expired);
    }

    [Fact]
    public void BufferedTurnsAndReversalsRespectWallsAtDifferentFrameRates()
    {
        var games = new[] { NewGame(Board()), NewGame(Board()) };

        for (int i = 0; i < games.Length; i++)
        {
            var game = games[i];
            game.Start(1);
            game.Advance(Rules.Opening + 0.03);
            game.Key('>');
            int fps = i == 0 ? 30 : 120;

            for (int frame = 0; frame < fps / 5; frame++)
                game.Advance(1d / fps);

            float x = game.Field.Hero.Position.X;
            game.Key('<');
            game.Advance(0.05);
            Assert.True(game.Field.Hero.Position.X < x);
            game.Key('^');
            game.Advance(0.22);
            Assert.Equal(29, game.Field.Hero.Cell);
            Assert.False(game.Field.Hero.Moving);
        }

        Assert.Equal(games[0].Current.Score, games[1].Current.Score);
    }

    [Fact]
    public void LocalLeaderboardHandlesMalformedUnavailableAndReadOnlyStorage()
    {
        var store = new TestStore { Json = "broken" };
        var scores = new Leaderboard(store);
        Assert.Empty(scores.Entries);

        for (int i = 1; i <= 13; i++)
            scores.Add("ABC", 100 * i, i);

        var restored = new Leaderboard(store);
        Assert.Equal(10, restored.Entries.Count);
        Assert.Equal(1300, restored.Best);
        Assert.Equal(13, restored.Entries[0].Level);
        Assert.Equal(400, restored.Entries[^1].Score);
        store.Fail = true;
        var fallback = new Leaderboard(store);
        fallback.Add("AAA", 300, 1);
        Assert.True(fallback.Temporary);
        Assert.Equal(300, fallback.Best);
    }

    private static ArcadeGame NewGame(Maze board) =>
        new(board, new Leaderboard(new TestStore()), new Random(42), _ => { });

    private static Maze Board(int ghostCell = 52, bool power = false, Maze.Contact? player = null)
    {
        var cells = Enumerable.Repeat(Cell.Wall, Maze.Width * Maze.Height).ToArray();
        Array.Fill(cells, Cell.Open, 29, 25);
        cells[30] = power ? Cell.Power : Cell.Dot;
        cells[49] = Cell.Dot;
        cells[3 * Maze.Width + 10] = Cell.Open;
        var starts = Rules.Ghosts.ToDictionary(key => key, _ => ghostCell);
        starts.Add("player", 29);
        starts.Add("fruit", 45);
        var contacts = starts.Keys.ToDictionary(x => x, _ => new Maze.Contact(1, 1, new(6, 6, 20, 20)));

        if (player is { } contact)
            contacts["player"] = contact;

        return new Maze(cells, starts, contacts);
    }
}

internal sealed class TestStore : IScoreStore
{
    internal string? Json { get; set; }
    internal bool Fail { get; set; }

    public string? Read() => Fail ? throw new IOException() : Json;

    public void Write(string json) => Json = Fail ? throw new IOException() : json;
}
