using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void StudioDefinitionSaveGuardsExtensionConflictAndAcceptedVersion() => RunSta(root =>
    {
        string source = Path.Combine(root, "source.gts");
        string wrong = Path.Combine(root, "copy.gani");
        string copy = Path.Combine(root, "copy.GTS");
        File.WriteAllText(source, NativeJson("gts"));
        using var studio = Host(root);
        var tab = studio.OpenDocument(source);
        var sheet = Assert.IsType<TilesheetEditorControl>(tab.Document.Editor).Document;
        var original = sheet.SourceVersion;
        sheet.RenameDefinition("edited");
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        Assert.False(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: wrong)));
        Assert.IsType<InvalidOperationException>(Assert.Single(errors));
        Assert.False(File.Exists(wrong));
        ReplaceMonitoredFile(source, NativeJson("gts", "external"));
        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        Assert.Equal(original, sheet.SourceVersion);
        Assert.True(sheet.IsDirty);
        Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: copy)));
        Assert.False(sheet.IsDirty);
        using var reopened = TilesheetDocument.Open(copy);
        Assert.Equal("edited", reopened.Definition.Name);
        Assert.Equal(reopened.SourceVersion, sheet.SourceVersion);
        using var other = TilesheetDocument.Open(source);
        Assert.Equal("external", other.Definition.Name);
    });

    [Fact]
    public void DefinitionSaveRechecksDestinationClaimedDuringValidation() => RunSta(root =>
    {
        string path = Path.Combine(root, "occupied.gani");
        string original = NativeJson("gani");
        File.WriteAllText(path, original);
        using var studio = Host(root);
        var tab = studio.NewDocument("gani");
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        studio.AllowInvalidSave = _ =>
        {
            studio.OpenDocument(path);
            return true;
        };

        Assert.False(AwaitUi(studio.SaveDocument(tab, destination: path)));
        var error = Assert.IsType<InvalidOperationException>(Assert.Single(errors));
        Assert.Contains("already open", error.Message);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Null(tab.Document.Path());
        Assert.True(tab.Document.Dirty());
    });

    [Fact]
    public void HiddenValidationStillHonorsAPropertyValidationVeto() => RunSta(root =>
    {
        using var studio = Host(root);
        var tab = studio.NewDocument("gsnd");
        var dock = Assert.Single(Descendants(tab.Document.Editor).OfType<DockPanel>());
        Assert.Single(dock.Contents.OfType<DockContent>(), pane => pane.Text == "Validation").Hide();
        Assert.True(tab.Document.ShowPane("Properties"));
        Application.DoEvents();
        var grid = Assert.Single(Descendants(tab.Document.Editor).OfType<PropertyGrid>());
        // The grid forwards focus to its native child editor.
        grid.Focus();
        Assert.True(grid.ContainsFocus);
        bool reject = true;
        int vetoes = 0;
        grid.Validating += (_, args) =>
        {
            if (reject)
            {
                vetoes++;
                args.Cancel = true;
            }
        };

        string destination = Path.Combine(root, "saved.gsnd");
        studio.SavePath = _ => destination;

        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        Assert.True(vetoes > 0);
        Assert.False(File.Exists(destination));
        Assert.True(tab.Document.Dirty());
        reject = false;
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        Assert.True(File.Exists(destination));
    });

    [Theory]
    [InlineData("gsnd")]
    [InlineData("gspr")]
    [InlineData("gscn")]
    [InlineData("gts")]
    [InlineData("gani")]
    public void HiddenValidationDoesNotBlockFocusedPropertySave(string format) => RunSta(root =>
    {
        using var studio = Host(root);
        var tab = studio.NewDocument(format);
        var model = tab.Document;
        var dock = Assert.Single(Descendants(model.Editor).OfType<DockPanel>());
        var validation = Assert.Single(dock.Contents.OfType<DockContent>(), pane => pane.Text == "Validation");
        validation.Hide();
        var properties = dock.Contents.OfType<DockContent>().First(pane => Descendants(pane).OfType<PropertyGrid>().Any());
        properties.Show();
        properties.Activate();
        Application.DoEvents();
        var grid = Descendants(properties).OfType<PropertyGrid>().First(control => control.Visible);
        grid.Focus();
        Assert.True(grid.ContainsFocus);
        string destination = Path.Combine(root, "saved." + format);
        studio.SavePath = _ => destination;

        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        Assert.True(validation.IsHidden);
        Assert.False(model.Dirty());
        Assert.True(File.Exists(destination));
    });
}
