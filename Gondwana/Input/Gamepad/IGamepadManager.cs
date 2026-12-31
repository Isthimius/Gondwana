namespace Gondwana.Input.Gamepad;

/// <summary>
/// Discovers connected gamepads and polls their state on independent schedules.
/// </summary>
/// <typeparam name="T">The adapter type exposed for each connected gamepad.</typeparam>
public interface IGamepadManager<out T> where T : IGamepadAdapter
{
    /// <summary>
    /// Gets the list of currently connected gamepad adapters.
    /// </summary>
    IReadOnlyCollection<T> ConnectedAdapters { get; }

    /// <summary>
    /// Refreshes the collection of connected and disconnected gamepad adapters.
    /// </summary>
    /// <remarks>
    /// The engine invokes this operation on the cadence configured by
    /// <see cref="Gondwana.Configuration.EngineConfiguration.GamepadConnectionUpdateFrequencyHz"/>.
    /// Implementations should keep connection discovery separate from live controller-state polling
    /// when the underlying backend permits it.
    /// </remarks>
    void UpdateConnections();

    /// <summary>
    /// Polls the current state of already-connected gamepad adapters.
    /// </summary>
    /// <remarks>
    /// The engine invokes this operation on the cadence configured by
    /// <see cref="Gondwana.Configuration.EngineConfiguration.GamepadPollFrequencyHz"/>.
    /// </remarks>
    void Poll();
}
