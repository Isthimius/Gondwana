using System.Reflection;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    /// <summary>Explicit visual assignments repaint their chosen resource without changing runtime startup preferences.</summary>
    /// <param name="packed">Whether the source images and definitions use exact packed identities.</param>
    /// <param name="assignmentKind">Tilesheet frame, animation frame, animation cycle, or double-click frame assignment.</param>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    [InlineData(false, 3)]
    public void TemplatePreviewImmediatelyFollowsAssignmentsAndRestoresUndoViews(bool packed, int assignmentKind) =>
        Sta(root =>
        {
            var (frame, animation, _) = MakeSpriteDragResources(
                root,
                packed,
                paint: PaintTemplatePreviewAtlas,
                configureAnimation: definition =>
                {
                    definition.ThrottleTime = 3600;
                    definition.Frames.Add(new() { Tilesheet = "terrain", RegionName = "ground", XTile = 0, YTile = 1 });
                });
            using var document = SpriteDocument.Create(root);
            var template = document.Definition;
            var other = document.AddDefinition();
            document.SelectDefinition(template);
            template.Visible = true;
            template.Frame = new() { Tilesheet = "terrain", RegionName = "ground", XTile = 0, YTile = 0 };
            template.StartAnimation = assignmentKind != 2;
            template.AnimationKey = template.StartAnimation ? "torch.burn" : null;
            var originalFrame = template.Frame;
            string? originalAnimation = template.AnimationKey;

            if (packed)
            {
                document.AddPackedTilesheetSource("terrain", frame.Address.Location.Path, frame.Address.Location.AssetEntryName!);
                document.AddPackedAnimationSource("torch.burn", animation.Address.Location.Path, animation.Address.Location.AssetEntryName!);
            }
            else
            {
                document.SetLooseTilesheetSource("terrain", frame.Address.Location.Path);
                document.SetLooseAnimationSource("torch.burn", animation.Address.Location.Path);
            }

            document.History.ResetSaved();
            using var editor = new SpriteEditorControl(document);
            using var host = ShowSpriteDropHost(editor);
            var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
            preview.Overlays.Clear();
            var surface = preview.DropSurface;
            var sources = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
            var animations = Descendants(editor).OfType<AnimationSourceBrowser<AnimationDefinition>>().Single();
            Color originalColor = template.StartAnimation ? Color.Coral : Color.SteelBlue;
            Color assignedColor = assignmentKind == 2 ? Color.Coral : Color.ForestGreen;
            AssertTemplatePreviewColor(surface, originalColor);

            ResourceDragData AssignedResource()
            {
                if (assignmentKind == 2)
                    return new ResourceDragData<AnimationDrag>(animation);

                if (assignmentKind == 1)
                {
                    animations.Select("torch.burn");
                    var definition = Assert.IsType<AnimationDefinition>(animations.SelectedSource);
                    var payload = editor.CreateAnimationFrameDrag(definition, definition.Frames[1]);
                    return new ResourceDragData<TilesheetFrameDrag>(Assert.IsType<TilesheetFrameDrag>(payload));
                }

                var source = Assert.Single(sources.SourceTree.Nodes.Cast<TreeNode>());
                sources.SourceTree.SelectedNode = source.Nodes[0];
                Assert.True(sources.SelectFrame(0, 1));
                var selected = SpriteEditorControl.CreateSourceFrameDrag(sources.Frames.Items[2]);
                return new ResourceDragData<TilesheetFrameDrag>(Assert.IsType<TilesheetFrameDrag>(selected));
            }

            void Drop(ResourceDragData data)
            {
                var args = AtTemplatePreview(surface, data);
                RaiseSpriteDrag(surface, "Enter", args);
                Assert.Equal(DragDropEffects.Copy, args.Effect);
                RaiseSpriteDrag(surface, "Drop", args);
                Assert.Equal(DragDropEffects.Copy, args.Effect);
            }

            void Assign()
            {
                var resource = AssignedResource();

                if (assignmentKind == 3)
                    typeof(ListView).GetMethod("OnItemActivate", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(sources.Frames, [EventArgs.Empty]);
                else
                    Drop(resource);
            }

            Assign();
            AssertTemplatePreviewColor(surface, assignedColor);
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, assignedColor);
            Assert.Equal(assignmentKind != 2, template.StartAnimation);
            Assert.True(template.Visible);
            Assert.True(document.IsDirty);

            if (assignmentKind == 2)
            {
                Assert.Equal("torch.burn", template.AnimationKey);
                Assert.Equal(originalFrame, template.Frame);
            }
            else
            {
                Assert.Equal((0, 1), (template.Frame!.XTile, template.Frame.YTile));
                Assert.Equal(originalAnimation, template.AnimationKey);
            }

            document.History.Undo();
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, originalColor);
            Assert.Equal(originalFrame, template.Frame);
            Assert.Equal(originalAnimation, template.AnimationKey);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
            document.History.Redo();
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, assignedColor);

            long revision = document.Revision;

            // Reassigning an already authored value only changes which resource is inspected.
            Drop(assignmentKind == 2
                ? new ResourceDragData<TilesheetFrameDrag>(frame with { X = 0, Y = 0 })
                : new ResourceDragData<AnimationDrag>(animation));
            AssertTemplatePreviewColor(surface, originalColor);
            Assert.Equal(revision, document.Revision);
            Assign();
            AssertTemplatePreviewColor(surface, assignedColor);
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, assignedColor);
            Assert.Equal(revision, document.Revision);
            document.History.Undo();
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, originalColor);
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, assignedColor);

            editor.SelectDefinition(other);
            editor.SelectDefinition(template);
            Application.DoEvents();
            AssertTemplatePreviewColor(surface, originalColor);
            Assert.True(document.IsDirty);
            Assert.Equal(assignmentKind != 2, template.StartAnimation);
        });

    private static void PaintTemplatePreviewAtlas(Bitmap image)
    {
        using var graphics = Graphics.FromImage(image);
        graphics.FillRectangle(Brushes.SteelBlue, 0, 0, 16, 16);
        graphics.FillRectangle(Brushes.ForestGreen, 0, 16, 16, 16);
        graphics.FillRectangle(Brushes.Coral, 16, 16, 16, 16);
    }

    private static void AssertTemplatePreviewColor(Control surface, Color expected)
    {
        Assert.True(HasColor(surface, expected), $"Template preview did not show {expected.Name}.");

        foreach (var color in new[] { Color.SteelBlue, Color.ForestGreen, Color.Coral })
        {
            if (color.ToArgb() != expected.ToArgb())
                Assert.False(HasColor(surface, color), $"Template preview still showed {color.Name}.");
        }
    }
}
