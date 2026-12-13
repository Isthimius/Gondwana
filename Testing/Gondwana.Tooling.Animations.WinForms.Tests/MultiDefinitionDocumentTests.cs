using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

/// <summary>Verifies the editor owns the physical document independently of its active member.</summary>
public sealed class MultiDefinitionDocumentTests
{
    /// <summary>Selection, duplication, removal and Save As retain every other logical member.</summary>
    [Fact]
    public void EditAndSavePreservesAllMembers()
    {
        var root = Path.Combine(Path.GetTempPath(), "MultiEditor-" + Guid.NewGuid());
        Directory.CreateDirectory(root);

        try
        {
            var path = Path.Combine(root, "members.gani");
            var first = new AnimationDefinition { Key = "first" };
            var second = new AnimationDefinition { Key = "second" };
            AnimationDefinitionSerializer.Instance.SaveAll(path, [first, second]);
            var document = AnimationDocument.Open(path);
            var original = document.Definition;
            document.SelectDefinition(document.Definitions[1]);
            Assert.False(document.IsDirty);
            Assert.Same(original, document.Definitions[0]);
            Assert.Throws<InvalidDataException>(() => document.RenameDefinition("first"));
            var duplicate = document.DuplicateDefinition();
            Assert.Equal(3, document.Definitions.Count);
            Assert.NotEqual("second", duplicate.Key);
            document.AddDefinition();
            Assert.True(document.RemoveDefinition(duplicate));
            document.SelectDefinition(original);
            var destination = Path.Combine(root, "nested", "members.gani");
            document.Save(destination, allowInvalid: true);
            Assert.False(document.IsDirty);
            Assert.Same(original, document.SelectedDefinition);
            Assert.Equal(3, AnimationDefinitionSerializer.Instance.LoadAll(destination).Count);
            Assert.Equal("second", document.Definitions[1].Key);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ExternalSourcesBelongToGaniDocumentAcrossSelectionsSaveAsAndReload()
    {
        var root = Path.Combine(Path.GetTempPath(), "SharedGani-" + Guid.NewGuid());
        Directory.CreateDirectory(root);

        try
        {
            using var document = AnimationDocument.Create(root);
            document.Definition.Key = "first";
            document.AddDefinition();
            var other = document.Definition;
            var external = Path.Combine(root, "elsewhere", "walk.gani");
            var resource = new Gondwana.Tooling.Assets.AuthoringResource(
                external, Gondwana.Assets.AssetTypes.AnimationDefinition);
            Assert.True(document.AddAnimationSource("walk", resource));
            Assert.Single(document.AnimationSources);

            document.SelectDefinition(document.Definitions[0]);
            Assert.Equal("walk", Assert.Single(document.AnimationSources).AnimationKey);
            document.SelectDefinition(other);
            Assert.False(document.AddAnimationSource("WALK", resource));

            var saved = Path.Combine(root, "nested", "members.gani");
            document.Save(saved, allowInvalid: true);
            var persisted = AnimationDefinitionSerializer.Instance.LoadDocument(saved);
            Assert.Equal(2, persisted.Definitions.Count);
            Assert.Equal("walk", Assert.Single(persisted.AnimationSources).AnimationKey);
            Assert.Equal(external, Path.GetFullPath(persisted.AnimationSources[0].GaniPath!,
                Path.GetDirectoryName(saved)!));

            var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(saved));
            Assert.NotNull(json["AnimationSources"]);
            Assert.All(((Newtonsoft.Json.Linq.JArray)json["Definitions"]!), member =>
                Assert.Null(member["AnimationSources"]));

            var source = Assert.Single(document.AnimationSources);
            Assert.True(document.RemoveAnimationSource(source));
            Assert.Empty(document.AnimationSources);
            document.History.Undo();
            Assert.Same(source, Assert.Single(document.AnimationSources));

            using var reopened = AnimationDocument.Open(saved);
            Assert.Single(reopened.AnimationSources);
            reopened.SelectDefinition(reopened.Definitions[1]);
            Assert.Single(reopened.AnimationSources);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Atomic Save As never persists staging names and preserves every member's dependency base.</summary>
    [Fact]
    public void AtomicSaveUsesFinalPathForEveryMember()
    {
        var root = Path.Combine(Path.GetTempPath(), "PortableEditor-" + Guid.NewGuid());
        Directory.CreateDirectory(root);

        try
        {
            var document = AnimationDocument.Create(root);
            document.Definition.Key = "first";
            document.AddDefinition();

            foreach (var member in document.Definitions)
            {
                member.Source = AnimationDefinitionSource.LooseDefinitionFile(Path.Combine(root, "original.gani"));
                member.TilesheetSources.Add(new() { Tilesheet = "terrain", GtsPath = "terrain.gts" });
            }

            var destination = Path.Combine(root, "nested", "members.gani");
            document.Save(destination, allowInvalid: true);
            document.Save(destination, allowInvalid: true);
            var json = File.ReadAllText(destination);
            Assert.DoesNotContain(".tmp", json);
            Assert.DoesNotContain("GaniFilePath", json);
            Assert.DoesNotContain(root.Replace("\\", "\\\\"), json);
            var reloaded = AnimationDocument.Open(destination);
            Assert.Equal(2, reloaded.Definitions.Count);

            foreach (var member in reloaded.Definitions)
            {
                Assert.Equal(
                    Path.Combine(root, "terrain.gts"),
                    Path.GetFullPath(member.TilesheetSources[0].GtsPath!, reloaded.BaseDirectory));

                Assert.Equal(destination, member.Source.GaniFilePath);
            }

            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(destination)!, "*.tmp"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
