using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

public sealed partial class EditorInteractionTests
{
    [Fact]
    public void StandaloneDefinitionSaveGuardsExtensionConflictAndAcceptedVersion() => RunSta(() =>
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string source = Path.Combine(root.FullName, "source.gts");
            string wrong = Path.Combine(root.FullName, "copy.gani");
            string copy = Path.Combine(root.FullName, "copy.GTS");

            using (var bitmap = new Bitmap(32, 32))
                bitmap.Save(Path.Combine(root.FullName, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);

            TilesheetDefinitionSerializer.Instance.SaveAll(source, [new()
            {
                Name = "original",
                Image = new() { FilePath = "atlas.png" },
                Regions = [new() { Name = "default", Area = new(0, 0, 32, 32), TileSize = new(16, 16) }]
            }]);
            using var host = new MainForm();
            var tabs = Field<StandaloneWorkspace<EditorDocument>>(host, "_tabs");
            using var tab = new EditorDocument(TilesheetDocument.Open(source), (_, _) => false);
            var model = tab.Document;
            var original = model.SourceVersion;
            model.RenameDefinition("edited");
            Assert.Empty(tab.Editor.UpdateValidation());
            var errors = new List<Exception>();
            int refreshes = 0;

            bool Save(string destination) => tabs.SaveDefinition(
                tab, model, tab.Editor, true, new("Tilesheets|*.gts", () => "sheet.gts"),
                () => refreshes++, _ => { }, errors.Add, destination: destination);

            Assert.False(Save(wrong));
            Assert.IsType<InvalidOperationException>(Assert.Single(errors));
            Assert.False(File.Exists(wrong));
            File.WriteAllText(source, "external");
            Assert.False(Save(source));
            Assert.IsType<DocumentSourceConflictException>(errors[1]);
            Assert.Equal("external", File.ReadAllText(source));
            Assert.Equal(original, model.SourceVersion);
            Assert.True(model.IsDirty);
            Assert.Equal(0, refreshes);
            Assert.True(Save(copy));
            Assert.Equal(1, refreshes);
            Assert.Equal(copy, model.FilePath);
            Assert.False(model.IsDirty);
            using var reopened = TilesheetDocument.Open(copy);
            Assert.Equal("edited", reopened.Definition.Name);
            Assert.Equal(reopened.SourceVersion, model.SourceVersion);
            Assert.Equal("external", File.ReadAllText(source));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    });
}
