namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    // Suggestions are optional. Rebuild them only when opening the rule editor so
    // normal scene edits do not keep walking the tiles and every source frame.
    internal IEnumerable<string> TerrainNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        void Include(string? name)
        {
            if (!string.IsNullOrWhiteSpace(name))
                names.Add(name);
        }

        foreach (var profile in Definition.NavigationProfiles)
        {
            foreach (var rule in profile.Rules)
                Include(rule.Terrain);
        }

        foreach (var layer in Definition.Layers)
        {
            foreach (var cell in layer.Tiles)
                Include(cell.Navigation?.Terrain);
        }

        foreach (var source in _tilesheetSources)
        {
            foreach (var region in source.Definition.Regions)
            {
                Include(region?.Navigation?.Terrain);

                foreach (var frame in region?.Frames ?? [])
                    Include(frame?.Navigation?.Terrain);
            }
        }

        return names;
    }
}
