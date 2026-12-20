using System.Numerics;
using Gondwana.Drawing;
using Gondwana.Drawing.Sprites;

namespace Gondwana.Demos.MazeChase;

internal sealed class ScenePresenter(MazeContent content, BoardDrawing? board = null)
{
    private PlayerSession? _previous;
    private int _remaining = -1;

    internal void Update(ArcadeGame game)
    {
        var layer = content.Layer;
        bool visible = game.Mode is not (Screen.Title or Screen.Splash or Screen.Initials or Screen.Scores);

        if (layer.Visible != visible)
            layer.Visible = visible;

        if (!visible)
            return;

        var session = game.Current;
        var field = game.Field;

        if (_previous != session || session.Remaining.Count != _remaining)
        {
            foreach (int cell in content.Maze.Pickups)
            {
                bool remaining = session.Remaining.Contains(cell);

                if (board is null)
                    SetVisible(layer[cell % Maze.Width, cell / Maze.Width]!, remaining);
                else
                    board.SetPickup(cell, remaining);
            }

            _previous = session;
            _remaining = session.Remaining.Count;
        }

        var player = content.Actors["player"];
        Pose(player, field.Hero.Position, field.Dead ? "defeat" : "player.default");
        player.Rotation = field.Hero.Direction switch
        {
            Heading.Down => 90,
            Heading.Left => 180,
            Heading.Up => 270,
            _ => 0
        };

        foreach (var enemy in field.Enemies)
        {
            var body = content.Actors[enemy.Name];
            var eyes = content.Actors[enemy.Name + ".eyes"];
            string state = field.PowerLeft switch
            {
                > Rules.Warning => "fright",
                > 0 => "flash",
                _ => enemy.Name + ".default"
            };

            Pose(body, enemy.Position, state);
            SetVisible(body, enemy.Waiting <= 0 || field.PowerLeft <= 0);
            Pose(eyes, enemy.Position, enemy.Direction switch
            {
                Heading.Up => "eyes.up",
                Heading.Down => "eyes.down",
                Heading.Right => "eyes.right",
                _ => "eyes.left"
            });
        }

        var fruit = content.Actors["fruit"];
        SetVisible(fruit, field.Fruit is not null);

        if (field.Fruit is not null)
            Pose(fruit, field.Fruit.Position, Rules.Fruit[field.Variety]);
    }

    private static void SetVisible(Tile tile, bool visible)
    {
        if (tile.Visible != visible)
            tile.Visible = visible;
    }

    private static void Pose(Sprite sprite, Vector2 position, string state)
    {
        if (sprite.CurrentState != state)
            sprite.SetState(state);

        if (sprite.GetPosition() != position)
            sprite.SetPosition(position);
    }
}
