using System.ComponentModel;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void MemberNavigationReportsWhetherTheEditorAcceptedTheSwitch()
    {
        var flow = PreviewAnimation("animation.gaf");
        var jump = PreviewAnimation("animation.gaf");
        jump.Key = "water.jump";
        var members = new[] { flow, jump };
        var current = flow;

        Assert.False(DefinitionMember.Select(AssetTypes.AnimationDefinition, jump.Key, members,
            cycle => cycle.Key, requested => Assert.Same(jump, requested), () => current));
        Assert.Same(flow, current);

        Assert.True(DefinitionMember.Select(AssetTypes.AnimationDefinition, jump.Key, members,
            cycle => cycle.Key, requested => current = requested, () => current));
        Assert.Same(jump, current);
    }

    [Fact]
    public void PackedMemberNavigationSavesTheFrameOnTheSelectedCycleOnly() => RunSta(root =>
    {
        const string name = "animation.gaf";
        const string entry = "definitions/water.gani";
        string path = CreatePreviewArchive(root, name, Color.Red);
        var jump = PreviewAnimation(name);
        jump.Key = "water.jump";

        using (var package = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            var json = AnimationDefinitionSerializer.Instance.ToDocumentJson(new()
            {
                Definitions = [PreviewAnimation(name), jump]
            });
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(json));
            package.Add(AssetTypes.AnimationDefinition, entry, bytes);
            package.Save();
        }

        using var studio = Host(root);
        var tab = studio.OpenDocument(new AssetLocation(AssetTypes.AnimationDefinition, path, entry));
        var editor = Assert.IsType<AnimationEditorControl>(tab.Document.Editor);
        var rows = Assert.IsAssignableFrom<ListView>(Private(editor, "_frames"));
        var inspector = Assert.IsAssignableFrom<PropertyGrid>(Private(editor, "_sourceProperties"));
        Assert.True(tab.Document.SelectMember("water.flow"));
        rows.Items[0].Selected = true;
        Application.DoEvents();
        var previous = inspector.SelectedObject;
        Assert.NotNull(previous);
        Assert.True(tab.Document.SelectMember("water.jump"));
        Application.DoEvents();
        Assert.NotSame(previous, inspector.SelectedObject);
        rows.SelectedIndices.Clear();
        rows.Items[0].Selected = true;
        Application.DoEvents();
        var current = inspector.SelectedObject;
        Assert.NotNull(current);
        var duration = TypeDescriptor.GetProperties(current)["DurationSeconds"];
        Assert.NotNull(duration);
        duration.SetValue(current, .375);
        Assert.True(AwaitUi(studio.SaveDocument(tab)));
        Assert.False(tab.Document.Dirty());
        using var archive = StudioArchiveSnapshot.Open(path, null);
        using var reopened = AnimationDocument.Open(archive.Archive, entry);
        Assert.Null(reopened.Definitions.Single(cycle => cycle.Key == "water.flow").Frames[0].DurationSeconds);
        Assert.Equal(.375, reopened.Definitions.Single(cycle => cycle.Key == "water.jump").Frames[0].DurationSeconds);
    });
}
