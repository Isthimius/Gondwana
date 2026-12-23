using Microsoft.Extensions.Logging;
using static SDL2.SDL;

namespace Gondwana.Input.Gamepad.SDL2;

/// <summary>
/// Manages SDL2-based gamepad connections, disconnections, and state updates for the application.
/// </summary>
public sealed class SdlGamepadManager : IGamepadManager<SdlGamepadAdapter>
{
    /// <summary>
    /// Gets the singleton instance of the <see cref="SdlGamepadManager"/>, if it has been started.
    /// </summary>
    public static SdlGamepadManager? Instance { get; private set; }

    private readonly Dictionary<int, SdlGamepadAdapter> _connected = new();

    /// <summary>
    /// Gets the collection of currently connected gamepad adapters.
    /// </summary>
    public IReadOnlyCollection<SdlGamepadAdapter> ConnectedAdapters => _connected.Values;

    private SdlGamepadManager()
    {
        if (SDL_Init(SDL_INIT_GAMECONTROLLER) < 0)
            throw new InvalidOperationException($"SDL gamepad initialization failed: {SDL_GetError()}");

        _ = SDL_GameControllerEventState(SDL_DISABLE); // Polling only

        if (Engine.Logger.IsEnabled(LogLevel.Information))
            Engine.Logger.LogInformation("SdlGamepadManager initialized. Polling enabled.");
    }

    /// <summary>
    /// Starts the SDL gamepad manager and returns the singleton instance.
    /// </summary>
    /// <returns>The singleton <see cref="SdlGamepadManager"/> instance.</returns>
    public static SdlGamepadManager Start()
    {
        if (Instance == null)
            Instance = new SdlGamepadManager();

        return Instance;
    }

    /// <summary>
    /// Stops the SDL gamepad manager, disposes all connected gamepad adapters, and clears the singleton instance.
    /// </summary>
    public static void Stop()
    {
        if (Instance != null)
        {
            if (Engine.Logger.IsEnabled(LogLevel.Information))
                Engine.Logger.LogInformation("SdlGamepadManager stopped. Disposing gamepad adapters...");

            foreach (var adapter in Instance._connected.Values)
                adapter.Dispose();

            Instance._connected.Clear();
            Instance = null;
        }
    }

    /// <summary>
    /// Checks SDL controller devices for connection and disconnection changes.
    /// </summary>
    public void UpdateConnections()
    {
        var stillConnected = new HashSet<int>();

        for (int i = 0; i < SDL_NumJoysticks(); i++)
        {
            if (SDL_IsGameController(i) == SDL_bool.SDL_FALSE)
                continue;

            stillConnected.Add(i);

            if (!_connected.ContainsKey(i))
            {
                _connected[i] = new SdlGamepadAdapter(i);

                if (Engine.Logger.IsEnabled(LogLevel.Information))
                    Engine.Logger.LogInformation("Gamepad connected: SDL_CONTROLLER_{ControllerIndex}", i);
            }
        }

        foreach (var index in _connected.Keys.Except(stillConnected).ToList())
        {
            if (Engine.Logger.IsEnabled(LogLevel.Information))
                Engine.Logger.LogInformation("Gamepad disconnected: SDL_CONTROLLER_{ControllerIndex}", index);

            _connected[index].Dispose();
            _connected.Remove(index);
        }
    }

    /// <summary>
    /// Refreshes SDL controller state and polls all currently connected adapters.
    /// </summary>
    public void Poll()
    {
        SDL_GameControllerUpdate();

        foreach (var adapter in _connected.Values)
            adapter.Poll();
    }

    /// <summary>
    /// Performs the legacy combined connection and state refresh.
    /// </summary>
    [Obsolete("Use UpdateConnections() and Poll() separately.")]
    public void Update()
    {
        UpdateConnections();
        Poll();
    }
}
