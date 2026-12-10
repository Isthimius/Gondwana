using System.ComponentModel;
using System.Drawing.Design;
using System.Text;
using System.Windows.Forms.Design;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NextCycleChoicesUseEachMembersExactFirstFrameAndOneUndo(bool packed) =>
        WithNextCycleEditor(packed, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            var context = new NextCycleContext(adapter, property);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var borrowed = Assert.Single(Field<List<TilesheetSource>>(editor, "_sources"));
            var provider = adapter.Visuals!;
            TilesheetSource[] owned = [];
            AssertNextCycleColor(adapter, Color.Red);
            var service = new NextCycleEditorService(list =>
            {
                Assert.Equal(5, list.Choices.Count);
                int idle = list.Choices.IndexOf("ACTOR.IDLE");
                var choice = list.Choices[idle];
                Assert.Equal("actor.idle", choice.Value);
                Assert.Contains(packed ? "resources.gaf/animations/cycles.gani" : "cycles.gani", choice.Text);
                Assert.Equal(new Rectangle(16, 0, 16, 16), choice.Preview!.Value.SourceBounds);
                Assert.Equal(Color.Blue.ToArgb(), choice.Preview.Value.Image.GetPixel(20, 8).ToArgb());
                Assert.Same(borrowed.Image, list.Choices[list.Choices.IndexOf("actor.walk")].Preview!.Value.Image);
                Assert.NotSame(borrowed.Image, choice.Preview.Value.Image);
                owned = Field<List<TilesheetSource>>(provider, "_owned").ToArray();
                Assert.Single(owned); // The two members using the second GTS share its decoded image.
                SelectNextCycleRow(list, idle, Keys.Enter);
            });

            object? selected = chooser.EditValue(context, service, adapter.NextCycleKey);
            Assert.Equal("actor.idle", selected);
            Assert.False(document.IsDirty);
            property.SetValue(adapter, selected);
            Application.DoEvents();
            Assert.Equal("actor.idle", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
            Assert.All(owned, source => Assert.Null(source.Image));
            Assert.NotNull(borrowed.Image);
            Assert.Equal(new[] { "actor.walk", "actor.idle", "actor.jump", "(self)" }, document.Definitions.Select(member => member.Key));
            document.History.Undo();
            Application.DoEvents();
            Assert.Null(document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Red);
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal("actor.idle", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
        });

    [Theory]
    [InlineData("Escape")]
    [InlineData("Dismiss")]
    [InlineData("Reload")]
    [InlineData("Definition")]
    public void NextCycleChoicesCancelAndRejectStaleSourceOrMemberSelection(string action) =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var original = document.Definition;
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var context = new NextCycleContext(adapter, property);
            var service = new NextCycleEditorService(list =>
            {
                int index = list.Choices.IndexOf("actor.idle");
                list.SelectedIndices.Clear();
                list.Items[index].Selected = true;
                Assert.Null(original.NextCycleKey);

                if (action == "Escape")
                    SelectNextCycleRow(list, index, Keys.Escape);
                else if (action is "Reload" or "Definition")
                {
                    SelectNextCycleRow(list, index, Keys.Enter);

                    if (action == "Reload")
                        editor.ReloadSources();
                    else
                        editor.SelectDefinition(document.Definitions[1]);

                    Application.DoEvents();
                    Assert.False(list.Choices[index].CanSelect);
                    Assert.Null(list.Choices[index].Preview);
                    Assert.False(list.Choices[0].CanSelect);
                }
            });

            Assert.Equal(string.Empty, chooser.EditValue(context, service, adapter.NextCycleKey));
            Assert.All(document.Definitions, member => Assert.Null(member.NextCycleKey));
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void NextCycleChoicesKeepSelfLiteralKeysManualTextAndAmbiguityDistinct() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var properties = TypeDescriptor.GetProperties(adapter);
            Assert.DoesNotContain(properties.Cast<PropertyDescriptor>(), property => property.Name == "RequireRegisteredTypes");
            var property = properties[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            Assert.True(property.Converter.CanConvertFrom(typeof(string)));
            Assert.Equal(" arbitrary.KEY ", property.Converter.ConvertFromString(" arbitrary.KEY "));
            adapter.NextCycleKey = " ACTOR.IDLE ";
            Application.DoEvents();
            Assert.Equal("ACTOR.IDLE", document.Definition.NextCycleKey);
            Assert.Equal("ACTOR.IDLE", property.Converter.ConvertToString(adapter.NextCycleKey));
            AssertNextCycleColor(adapter, Color.Blue);
            var source = (IThumbnailPropertySource)adapter;
            var choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            Assert.Equal(5, choices.Count);
            Assert.True(choices[choices.IndexOf("ACTOR.IDLE")].CanSelect);
            int literal = choices.IndexOf("(self)");
            Assert.True(literal > 0);
            Assert.Equal(string.Empty, choices[0].Value);
            Assert.Equal("(self)", choices[literal].Value);
            Assert.NotEqual(choices[0].Text, choices[literal].Text);
            property.SetValue(adapter, choices[literal].Value);
            Application.DoEvents();
            Assert.Equal("(self)", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
            adapter.NextCycleKey = "   ";
            Application.DoEvents();
            Assert.Null(document.Definition.NextCycleKey);
            adapter.NextCycleKey = "external.cycle";
            Application.DoEvents();
            choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            var unresolved = choices[choices.IndexOf(adapter.NextCycleKey)];
            Assert.Contains("external.cycle (unavailable)", unresolved.Text);
            Assert.False(unresolved.CanSelect);
            Assert.Null(unresolved.Preview);
            Assert.Equal("external.cycle", property.Converter.ConvertToString(adapter.NextCycleKey));
            adapter.NextCycleKey = "actor.idle";
            document.Edit(document.Definitions[2], "Duplicate logical key", () => document.Definitions[2].Key = "ACTOR.IDLE");
            Application.DoEvents();
            choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            var ambiguous = choices[choices.IndexOf(adapter.NextCycleKey)];
            Assert.Contains("ambiguous", ambiguous.Text);
            Assert.False(ambiguous.CanSelect);
            Assert.Null(ambiguous.Preview);
        });

    private static void AssertNextCycleColor(AnimationPropertyAdapter adapter, Color expected)
    {
        var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
        var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
        using var bitmap = new Bitmap(24, 24);

        using (var graphics = Graphics.FromImage(bitmap))
            chooser.PaintValue(new(new NextCycleContext(adapter, property), adapter.NextCycleKey, graphics,
                new Rectangle(Point.Empty, bitmap.Size)));

        Assert.Equal(expected.ToArgb(), bitmap.GetPixel(12, 12).ToArgb());
    }

    private static void WithNextCycleEditor(bool packed, Action<AnimationEditorControl, AnimationDocument> test) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateNextCycleDocument(directory, packed);
            using var form = new Form { Opacity = 0, ShowInTaskbar = false, Size = new(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            form.Controls.Add(editor);
            form.Show();
            Application.DoEvents();
            test(editor, document);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private static AnimationDocument CreateNextCycleDocument(string directory, bool packed)
    {
        string[] folders = ["first", "second"];
        Color[] colors = [Color.Red, Color.Blue];
        var sheets = new TilesheetDefinition[2];
        var imageBytes = new byte[2][];

        for (int i = 0; i < folders.Length; i++)
        {
            string folder = Path.Combine(directory, folders[i]);
            string path = CreateGts(folder);
            sheets[i] = TilesheetDefinitionSerializer.Instance.Load(path);
            using var image = new Bitmap(32, 16);

            using (var graphics = Graphics.FromImage(image))
                graphics.Clear(colors[i]);

            using var bytes = new MemoryStream();
            image.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
            imageBytes[i] = bytes.ToArray();
            File.WriteAllBytes(Path.Combine(folder, "sheet.png"), imageBytes[i]);

            if (packed)
                sheets[i].Image = new() { AssetEntryName = $"images/{folders[i]}.png" };
        }

        AnimationDefinition Member(string key, int source) => new()
        {
            Key = key,
            Frames = [new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = source }],
            TilesheetSources =
            [
                packed
                    ? AnimationTilesheetSourceDefinition.Packed("test-sheet", "resources.gaf", $"{folders[source]}/sheet.gts")
                    : AnimationTilesheetSourceDefinition.Loose("test-sheet", $"{folders[source]}/sheet.gts")
            ]
        };

        AnimationDefinition[] members = [Member("actor.walk", 0), Member("actor.idle", 1), Member("actor.jump", 0), Member("(self)", 1)];
        string gani = Path.Combine(directory, "cycles.gani");

        if (!packed)
        {
            AnimationDefinitionSerializer.Instance.SaveAll(gani, members);
            return AnimationDocument.Open(gani);
        }

        using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "resources.gaf"),
            password: null, encrypt: false, register: false);

        for (int i = 0; i < folders.Length; i++)
        {
            using var image = new MemoryStream(imageBytes[i]);
            archive.Add(AssetTypes.Image, $"images/{folders[i]}.png", image);
            using var sheet = new MemoryStream(Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheets[i])));
            archive.Add(AssetTypes.TilesheetDefinition, $"{folders[i]}/sheet.gts", sheet);
        }

        using var data = new MemoryStream(Encoding.UTF8.GetBytes(
            AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [.. members] })));
        archive.Add(AssetTypes.AnimationDefinition, "animations/cycles.gani", data);
        archive.Save();
        return AnimationDocument.Open(archive, "animations/cycles.gani");
    }

    private static void SelectNextCycleRow(ThumbnailChoiceList list, int index, Keys key)
    {
        list.SelectedIndices.Clear();
        list.Items[index].Selected = true;
        list.Items[index].Focused = true;
        list.EnsureVisible(index);
        typeof(Control).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(list, [new KeyEventArgs(key)]);
    }

    private sealed class NextCycleContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public IContainer? Container => null;
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => property;
        public object? GetService(Type serviceType) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() { }
    }

    private sealed class NextCycleEditorService(Action<ThumbnailChoiceList> action) : IServiceProvider, IWindowsFormsEditorService
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() { }
        public DialogResult ShowDialog(Form dialog) => throw new NotSupportedException();

        public void DropDownControl(Control? control)
        {
            var list = Assert.IsType<ThumbnailChoiceList>(control);
            using var host = new Form { ClientSize = list.Size, Opacity = 0, ShowInTaskbar = false };
            host.Controls.Add(list);
            host.Show();
            Application.DoEvents();

            try
            {
                action(list);
            }
            finally
            {
                host.Controls.Remove(list);
            }
        }
    }
}
