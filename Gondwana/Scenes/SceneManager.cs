using System.Collections.ObjectModel;

namespace Gondwana.Scenes;

/// <summary>Owns global scene membership and collection-wide cleanup.</summary>
/// <remarks>Access independently of Engine. Membership and live-view enumeration use the engine thread.
/// Scene-local layers and collision registries remain owned by each scene.</remarks>
public sealed class SceneManager
{
    private static readonly Lazy<SceneManager> _instance = new(() => new SceneManager());

    /// <summary>Gets the independent scene manager singleton.</summary>
    public static SceneManager Instance => _instance.Value;

    private SceneManager()
    {
        _readOnlyAllScenes = _allScenes.AsReadOnly();
    }

    /// <summary>Gets the number of registered scenes, excluding Scene.Empty.</summary>
    public int Count => _allScenes.Count;

    internal void Register(Scene scene) => _allScenes.Add(scene);

    internal void Unregister(Scene scene) => _allScenes.Remove(scene);

    private readonly List<Scene> _allScenes = [];
    private readonly ReadOnlyCollection<Scene> _readOnlyAllScenes;

    /// <summary>
    /// Retrieves the first scene whose current ID matches, using case-sensitive comparison.
    /// </summary>
    /// <param name="id">The unique ID of the scene to retrieve.</param>
    /// <returns>
    /// The <see cref="Scene"/> with the matching ID, or <c>null</c> if no scene with that ID exists.
    /// </returns>
    /// <remarks>
    /// This method searches the global collection of all active scenes. Scenes are automatically
    /// added to this collection when created and removed when disposed. IDs may change after
    /// registration; duplicate IDs are permitted and the first matching registration wins.
    /// </remarks>
    public Scene? Get(string id) => _allScenes.Find(s => s.ID == id);

    /// <summary>
    /// Gets a detached list of current scene IDs in registration order, including duplicates.
    /// </summary>
    /// <returns>A <see cref="List{T}"/> of scene ID strings.</returns>
    /// <remarks>
    /// This method returns the IDs of all scenes that have been created and not yet disposed.
    /// It excludes null entries and provides a snapshot of active scene identifiers at the time of the call.
    /// </remarks>
    public List<string> GetIDs() => _allScenes.FindAll(s => s != null).ConvertAll(s => s.ID);

    /// <summary>
    /// Gets a read-only collection of all active scenes in the global scene collection.
    /// </summary>
    /// <returns>
    /// A <see cref="ReadOnlyCollection{T}"/> containing all active <see cref="Scene"/> instances.
    /// </returns>
    /// <remarks>
    /// This method provides access to all scenes that have been created and not yet disposed.
    /// The collection includes all scenes except the singleton <see cref="Scene.Empty"/> scene.
    /// Changes to the underlying collection (such as creating or disposing scenes) will be
    /// reflected in subsequent calls to this method.
    /// </remarks>
    public ReadOnlyCollection<Scene> GetAll() => _readOnlyAllScenes;

    /// <summary>
    /// Disposes all active scenes in the global scene collection, releasing all resources.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method iterates through all active scenes and calls <see cref="Scene.Dispose"/> on each one,
    /// effectively clearing the entire scene collection. This is typically used during engine
    /// shutdown or when resetting the application state.
    /// </para>
    /// <para>
    /// After calling this method, all scene references become invalid and should not be used.
    /// New scenes can be created after clearing.
    /// </para>
    /// </remarks>
    public void Clear()
    {
        var tmp = new List<Scene>(_allScenes);

        foreach (var scene in tmp)
            scene.Dispose();
    }
}
