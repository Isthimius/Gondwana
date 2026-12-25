using Gondwana;
using Gondwana.Scenes;

namespace MyGame.Shared;

/// <summary>Creates actors and overlays after the scene is bound to the host.</summary>
public sealed class GameObjects(GameScene scene, GameContent content)
{
    public Scene Scene => scene.Current;
    public GameContent Content => content;

    // TODO: Spawn any extra sprites needed at runtime.
    // The bound scene already includes the sprites placed in Studio.
    // Example after adding a sprite template named "hero" to the archive:
    //   var sprites = Engine.Instance.Managers.Sprites;
    //   var hero = sprites.GetTemplate("hero") ?? throw new InvalidOperationException("Missing hero");
    //   var ground = Scene["Ground"] ?? throw new InvalidOperationException("Missing Ground");
    //   sprites.CreateSprite(hero, ground, new(0, 0));
    public void CreateSprites()
    {
    }

    // TODO: Create direct-drawing primitives such as UI overlays or debug shapes.
    public void CreateDirectDrawings()
    {
    }
}
