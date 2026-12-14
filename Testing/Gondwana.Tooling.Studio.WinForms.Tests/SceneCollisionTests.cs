using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Scenes.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneCollisionEditsSurviveWorkingDirectoryReopenAndPlacementReset(bool packed) => RunSta(root =>
    {
        const string entry = "island.gscn";
        string loose = Path.Combine(root, entry);
        string path = packed ? Path.Combine(root, "world.gaf") : loose;
        SpriteDefinitionSerializer.Instance.SaveAll(Path.Combine(root, "scout.gspr"),
            [new() { Key = "scout", CollisionProfileName = "Actor" }]);
        SceneDefinitionSerializer.Instance.SaveAll(loose, [new()
        {
            ID = "island",
            SpriteSources = [SceneSpriteSourceDefinition.Loose("scout", "scout.gspr")],
            Layers = [new()
            {
                ID = "ground", Columns = 10, Rows = 10, TileWidth = 32, TileHeight = 32,
                Sprites =
                [
                    new() { Id = Guid.NewGuid(), TemplateKey = "scout", Nickname = "first" },
                    new() { Id = Guid.NewGuid(), TemplateKey = "scout", Nickname = "second", Position = new(1, 0) }
                ]
            }]
        }]);
        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
            archive.Add(AssetTypes.SceneDefinition, loose, entry);
            archive.Save();
            File.Delete(loose);
        }

        using var studio = Host(root);
        var location = new AssetLocation(AssetTypes.SceneDefinition, path, packed ? entry : null);
        var editor = Open();
        Inspect("CollisionGroups", dialog => Assert.Equal(4, Members(dialog).Items.Count));
        Inspect("CollisionProfiles", dialog => Assert.Equal(4, Members(dialog).Items.Count));
        Assert.False(editor.Document.IsDirty);
        Inspect("CollisionGroups", dialog => Add(dialog, "Enemies"));
        Inspect("CollisionProfiles", dialog =>
        {
            Add(dialog, "EnemySensor");
            var group = Descendants(dialog).OfType<ComboBox>().Single();
            Assert.Equal(ComboBoxStyle.DropDownList, group.DropDownStyle);
            group.SelectedItem = "Enemies";
            var targets = Descendants(dialog).OfType<CheckedListBox>().Single();
            targets.SetItemChecked(targets.Items.IndexOf("Actors"), true);
            var all = Descendants(dialog).OfType<CheckBox>().Single();
            all.Checked = true;
            Assert.False(targets.Enabled);
            all.Checked = false;
            Assert.True(targets.Enabled);
            Assert.Equal("Actors", Assert.Single(targets.CheckedItems.Cast<string>()));
        });

        var first = Select(0);
        Assert.Equal("Actor", first.PropertyDescriptor.GetValue(first.Instance));
        var converter = first.PropertyDescriptor.Converter;
        Assert.True(converter.GetStandardValuesExclusive(first));
        var choice = converter.GetStandardValues(first)!.Cast<string>().Single(name => name == "EnemySensor");
        first.PropertyDescriptor.SetValue(first.Instance, choice);
        SaveAndClose();
        editor = Open();
        Inspect("CollisionGroups", dialog => Assert.Single(Members(dialog).Items.Cast<object>(), row => row.ToString() == "Enemies · Custom"));
        Inspect("CollisionProfiles", dialog =>
        {
            SelectProfile(dialog);
            Assert.Equal("Enemies", Descendants(dialog).OfType<ComboBox>().Single().SelectedItem);
            Assert.False(Descendants(dialog).OfType<CheckBox>().Single().Checked);
            Assert.Equal("Actors", Assert.Single(Descendants(dialog).OfType<CheckedListBox>().Single().CheckedItems.Cast<string>()));
        });
        AssertInherited(1);
        first = Select(0);
        Assert.Equal("EnemySensor", first.PropertyDescriptor.GetValue(first.Instance));
        Assert.True(first.PropertyDescriptor.CanResetValue(first.Instance));
        first.PropertyDescriptor.ResetValue(first.Instance);
        Inspect("CollisionProfiles", dialog =>
        {
            SelectProfile(dialog);
            Descendants(dialog).OfType<CheckBox>().Single().Checked = true;
        });
        SaveAndClose();
        editor = Open();
        AssertInherited(0);
        AssertInherited(1);
        Assert.Equal("Enemies", Assert.Single(editor.Document.Definition.CollisionGroups));
        Assert.Equal("EnemySensor", Assert.Single(editor.Document.Definition.CollisionProfiles).Name);

        Inspect("CollisionGroups", dialog => Add(dialog, "Newcomers"));
        Inspect("CollisionProfiles", dialog =>
        {
            SelectProfile(dialog);
            var all = Descendants(dialog).OfType<CheckBox>().Single();
            var targets = Descendants(dialog).OfType<CheckedListBox>().Single();
            Assert.True(all.Checked);
            Assert.False(targets.Enabled);
            Assert.Contains("Newcomers", targets.Items.Cast<string>());
            all.Checked = false;
            Assert.Equal("Actors", Assert.Single(targets.CheckedItems.Cast<string>()));
        });

        Inspect("CollisionProfiles", dialog =>
        {
            var list = Members(dialog);
            list.SelectedItem = Assert.Single(list.Items.Cast<object>(), row => row.ToString() == "Actor · Built-in");
            var targets = Descendants(dialog).OfType<CheckedListBox>().Single();
            targets.SetItemChecked(targets.Items.IndexOf("Enemies"), true);
            Assert.Equal("Actor · Built-in · overridden", list.SelectedItem!.ToString());
        });
        var actor = Assert.Single(editor.Document.Definition.CollisionProfiles, profile => profile.Name == "Actor");
        Assert.Contains("Enemies", actor.CollidesWith);
        Assert.Contains("Actors", actor.CollidesWith);
        Inspect("CollisionProfiles", dialog =>
        {
            var list = Members(dialog);
            list.SelectedItem = Assert.Single(list.Items.Cast<object>(), row => row.ToString() == "Actor · Built-in · overridden");
            Descendants(dialog).OfType<Button>().Single(button => button.Text == "Restore built-in settings").PerformClick();
            Assert.Equal("Actor · Built-in", list.SelectedItem!.ToString());
        });
        Assert.Equal("EnemySensor", Assert.Single(editor.Document.Definition.CollisionProfiles).Name);

        static void SelectProfile(Form dialog)
        {
            var list = Members(dialog);
            list.SelectedItem = Assert.Single(list.Items.Cast<object>(), row => row.ToString() == "EnemySensor · Custom");
        }

        SceneEditorControl Open()
        {
            studio.Browser.RefreshDirectory();
            studio.Browser.SelectActiveDocument(location);
            WaitForArchives(studio.Browser);
            Assert.NotNull(studio.Browser.Tree.SelectedNode);
            studio.Browser.ActivateNode(studio.Browser.Tree.SelectedNode);
            Application.DoEvents();
            return Assert.IsType<SceneEditorControl>(studio.ActiveDocument!.Document.Editor);
        }

        void SaveAndClose()
        {
            Application.DoEvents();
            var tab = studio.ActiveDocument!;
            Assert.True(AwaitUi(studio.SaveDocument(tab)));
            tab.Close();
            Application.DoEvents();
            Assert.NotSame(tab, studio.ActiveDocument);
        }

        void Inspect(string property, Action<Form> change)
        {
            object scene = ((PropertyGrid)Private(editor, "_sceneProperties")).SelectedObject!;
            var field = TypeDescriptor.GetProperties(scene)[property]!;
            var modal = Assert.IsAssignableFrom<UITypeEditor>(field.GetEditor(typeof(UITypeEditor)));
            modal.EditValue(null, new CollisionDialogService(change), field.GetValue(scene));
            Application.DoEvents();
        }

        static ListBox Members(Form dialog) =>
            Descendants(dialog).OfType<ListBox>().Single(list => list.AccessibleName == "Members");

        static void Add(Form dialog, string name)
        {
            Descendants(dialog).OfType<Button>().Single(button => button.Text == "Add").PerformClick();
            Descendants(dialog).OfType<TextBox>().Single(box => box.AccessibleName == "Name").Text = name;
        }

        PlacementContext Select(int index)
        {
            var tree = (TreeView)Private(editor, "_structure");
            tree.SelectedNode = tree.Nodes[0].Nodes[0].Nodes[index];
            object sprite = ((PropertyGrid)Private(editor, "_selectionProperties")).SelectedObject!;
            return new(sprite, TypeDescriptor.GetProperties(sprite)["CollisionProfileName"]!);
        }

        void AssertInherited(int index)
        {
            var sprite = Select(index);
            Assert.Equal("Actor", sprite.PropertyDescriptor.GetValue(sprite.Instance));
            Assert.False(sprite.PropertyDescriptor.CanResetValue(sprite.Instance));
            Assert.Null(editor.Document.Definition.Layers[0].Sprites[index].Overrides);
        }
    });

    private sealed record PlacementContext(object Instance, PropertyDescriptor PropertyDescriptor) : ITypeDescriptorContext
    {
        public IContainer? Container => null;
        public object? GetService(Type type) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() { }
    }

    private sealed class CollisionDialogService(Action<Form> change) : IServiceProvider, IWindowsFormsEditorService
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() { }
        public void DropDownControl(Control? control) => throw new NotSupportedException();

        public DialogResult ShowDialog(Form dialog)
        {
            dialog.Show();
            Application.DoEvents();
            change(dialog);
            dialog.AcceptButton!.PerformClick();
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            dialog.Hide();
            return DialogResult.OK;
        }
    }
}
