namespace Gondwana.Games.MazeChase;

internal sealed partial class Cabinet
{
    private void Hud(ArcadeGame game)
    {
        const int x = (MazeRuntime.Width + Board) / 2;
        var player = game.Current;
        var field = game.Field;
        Box(Board, 0, MazeRuntime.Width - Board, MazeRuntime.Height, Ink);
        Box(Board + 9, 10, 269, 972, Border);
        Box(Board + 12, 13, 263, 966, Panel);
        Text("MAZE", x, 53, 8, Gold);
        Text("CHASE", x, 124, 7, Gold);
        Box(x - 98, 207, 196, 3, Border);
        Text("HIGH SCORE", x, 242, 3, Coral);
        Text($"{game.Best:D7}", x, 281, 4, White);

        for (int i = 0; i < game.Players.Length; i++)
        {
            var session = game.Players[i];
            int y = 364 + i * 102;
            Text($"PLAYER {i + 1}", x, y, 3, game.Active == i ? Sky : Dim);
            Text($"{session.Score:D7}", x, y + 35, 4, game.Active == i ? Gold : Dim);
        }

        Box(x - 98, 561, 196, 3, Border);
        Text($"LEVEL {player.Level:D2}", x, 604, 4, White);
        Icon("player", 1, x - 58, 699, 46);
        Text($"X {player.Lives}", x + 30, 685, 4, Gold);
        Text($"{player.Remaining.Count} DOTS", x, 773, 3, Sky);

        if (field.PowerLeft > 0)
        {
            Box(x - 98, 828, 196, 12, Border);
            Box(x - 98, 828, (float)(196 * field.PowerLeft / Rules.PowerSeconds(player.Level)), 12,
                field.PowerLeft < Rules.Warning ? Coral : Sky);
        }
        else
            Text($"+1 AT {player.NextLife}", x, 835, 2, Dim);

        Text("P  PAUSE", x, 901, 2, Dim);
        Text(!_content.HasAudio ? "AUDIO OFF" : game.Muted ? "M  UNMUTE" : "M  MUTE", x, 936, 2, Dim);

        if (field.PopupLeft > 0 && game.Mode == Screen.Playing)
        {
            int px = Math.Clamp((int)(field.PopupAt.X * Maze.Pixels + 16), 64, Board - 64);
            int py = Math.Max(5, (int)(field.PopupAt.Y * Maze.Pixels - 55 + 35 * field.PopupLeft));
            Text(field.Popup, px + 2, py + 2, 4, Ink);
            Text(field.Popup, px, py, 4, White);
        }

        switch (game.Mode)
        {
            case Screen.Ready:
                Banner($"PLAYER {game.Active + 1}", "READY!", Gold);
                break;
            case Screen.Paused:
                Banner("PAUSED", "P TO RESUME", Sky);
                break;
            case Screen.ConfirmExit:
                Banner("END GAME?", "ENTER  YES    ESC  NO", Coral);
                break;
            case Screen.Cleared:
                Banner("MAZE CLEAR", $"+ LEVEL {player.Level + 1}", Sky);
                break;
            case Screen.GameOver:
                Banner("GAME OVER", $"SCORE {player.Score}", Coral);
                break;
            case Screen.Playing when field.ExtraLifeLeft > 0:
                Text("EXTRA LIFE!", Mid, 451, 3, Gold);
                break;
        }
    }

    private void Banner(string title, string hint, uint color)
    {
        Box(Mid - 240, 390, 480, 156, Border);
        Box(Mid - 235, 395, 470, 146, Ink);
        Text(title, Mid, 418, 6, color);
        Text(hint, Mid, 489, 3, White);
    }
}
