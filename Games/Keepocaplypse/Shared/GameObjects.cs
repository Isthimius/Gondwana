using Gondwana;
using Gondwana.Scenes;

namespace Keepocaplypse.Shared;

/// <summary>Creates actors and overlays after the scene is bound to the host.</summary>
public sealed class GameObjects(GameScene scene, GameContent content)
{
    public Scene Scene => scene.Current;
    public GameContent Content => content;

    // TODO: Place sprites into the scene.
    // Scene is already created and bound when this runs.
    // Example:
    //   var frame = new Frame(mySheet, 0, 0);
    //   var sprite = SpriteManager.Instance.CreateSprite(Scene![0], frame);
    //   sprite.SetPosition(new(0, 0));
    //   sprite.Visible = true;
    public void CreateSprites()
    {
    }

    // TODO: Create direct-drawing primitives such as UI overlays or debug shapes.
    public void CreateDirectDrawings()
    {
    }
}
