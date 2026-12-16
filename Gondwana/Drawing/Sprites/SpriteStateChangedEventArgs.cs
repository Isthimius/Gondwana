namespace Gondwana.Drawing.Sprites;

/// <summary>Describes one change to a sprite's accepted logical state.</summary>
public sealed class SpriteStateChangedEventArgs : EventArgs
{
    /// <summary>The sprite whose state changed.</summary>
    public Sprite Sprite { get; }

    /// <summary>The previous state, or null if the sprite had no state.</summary>
    public string? PreviousState { get; }

    /// <summary>The newly accepted state, or null if the sprite's state was cleared.</summary>
    public string? CurrentState { get; }

    internal SpriteStateChangedEventArgs(Sprite sprite, string? previousState, string? currentState)
    {
        Sprite = sprite;
        PreviousState = previousState;
        CurrentState = currentState;
    }
}
