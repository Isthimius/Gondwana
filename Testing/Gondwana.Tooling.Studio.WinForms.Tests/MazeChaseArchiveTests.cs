using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Animations.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void MazeChasePackedAnimationSurvivesStudioSaveAndReopen() => RunSta(root =>
    {
        const string archiveName = "mazechase.gaf";
        var path = Path.Combine(root, archiveName);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", archiveName), path);
        var location = new AssetLocation(AssetTypes.AnimationDefinition, path, "motion.gani");

        using (var studio = Host(root))
        {
            studio.AllowInvalidSave = _ => false;
            studio.OpenDocument(path);
            studio.OpenDocument(new AssetLocation(AssetTypes.TilesheetDefinition, path, "arcade.gts"));
            studio.OpenDocument(new AssetLocation(AssetTypes.SpriteDefinition, path, "cast.gspr"));
            studio.OpenDocument(new AssetLocation(AssetTypes.SceneDefinition, path, "maze.gscn"));
            studio.OpenDocument(new AssetLocation(AssetTypes.AudioDefinition, path, "sound.gsnd"));
            var child = studio.OpenDocument(location);
            var editor = Assert.IsType<AnimationEditorControl>(child.Document.Editor);
            var document = editor.Document;
            document.SelectDefinition(document.Definitions.Single(x => x.Key == "player.default"));
            var frame = document.Definition.Frames[0];
            var changed = frame.DurationSeconds == 0.375 ? 0.25 : 0.375;
            document.Edit(frame, "Edit duration", () => frame.DurationSeconds = changed);
            Assert.True(AwaitUi(studio.SaveDocument(child)));
            Assert.False(child.Document.Dirty());

            using var stream = File.OpenRead(path);
            using var archive = AssetsFile.Load(stream, register: false);
            var saved = AnimationDefinitionSerializer.Instance.LoadDocument(archive, "motion.gani");
            Assert.Equal(changed, saved.Definitions.Single(x => x.Key == "player.default").Frames[0].DurationSeconds);
            Assert.Contains(saved.StateMachines, m => m.Key == "player.states");
        }
    });
}
