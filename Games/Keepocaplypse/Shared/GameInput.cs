using Gondwana;
using Gondwana.Input.Keyboard;

namespace Keepocaplypse.Shared;

/// <summary>Map input to game actions here. Native key codes stay in the platform host.</summary>
public sealed class GameInput
{
    private static Engine Engine => Engine.Instance;

    // TODO: Subscribe to keyboard events here after the adapter is initialized.
    public void OnKeyboardAdapterInitialized()
    {
    }

    // TODO: Subscribe to mouse events here after the adapter is initialized.
    public void OnMouseAdapterInitialized()
    {
    }

    // TODO: Attach gamepad behavior here after gamepad support is initialized.
    public void OnGamepadManagerInitialized()
    {
    }

    // TODO: Subscribe to touch or gesture events here after the adapter is initialized.
    public void OnTouchAdapterInitialized()
    {
    }

    // TODO: Unsubscribe any events subscribed during initialization to avoid memory leaks.
    public void UnhookEvents()
    {
    }
}
