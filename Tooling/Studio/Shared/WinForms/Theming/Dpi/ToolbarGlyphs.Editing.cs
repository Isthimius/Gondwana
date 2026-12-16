using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

public static partial class ToolbarGlyphs
{
    /// <summary>Shared semantic artwork assignments for editing commands.</summary>
    public enum EditingCommand { Add, Remove, Delete, Duplicate, Rename, Replace, Prune, Apply, Cancel, Select, Paint, Erase, Fill, Grid, Properties, Image, GafImage, Reload, ZoomOut, ZoomIn, Up, Down, Play, Pause, Restart, Step, Animation, RectangleErase, Stop, RotateLeft, RotateRight, FlipHorizontal, FlipVertical, Show, Hide, Drag, Color, Validate, Analyze, Dependencies, Reference, Warning, Plugin, RectanglePaint, Layers, Export, Install, Uninstall, Import, Move, AddUri, StateMachine, State }

    /// <summary>Loads the assigned editing artwork for the active theme and device-pixel size.</summary>
    public static Bitmap? CreateEditingBitmap(EditingCommand command, int pixels)
    {
        if (command == EditingCommand.State)
            return ToolingIconResources.CreateBitmap(IconProvider.Godot, "GraphNode.png", pixels);

        if (command is EditingCommand.GafImage or EditingCommand.ZoomOut or EditingCommand.ZoomIn or EditingCommand.Animation or EditingCommand.RectangleErase
            or EditingCommand.RectanglePaint or EditingCommand.Layers or EditingCommand.Export
            or EditingCommand.Import or EditingCommand.Move or EditingCommand.AddUri)
        {
            string icons8File = command switch
            {
                EditingCommand.GafImage => ToolingIconResources.GafFileName,
                EditingCommand.ZoomOut => "icons8-zoom.png",
                EditingCommand.ZoomIn => "icons8-zoom_1.png",
                EditingCommand.Animation => "icons8-video.png",
                EditingCommand.RectangleErase => "icons8-no-filling.png",
                EditingCommand.RectanglePaint => "icons8-rectangle.png",
                EditingCommand.Layers => "icons8-layers.png",
                EditingCommand.Export => "icons8-export.png",
                EditingCommand.Import => "icons8-import.png",
                EditingCommand.Move => "icons8-move-to-folder.png",
                EditingCommand.AddUri => "icons8-add-link.png",
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            };

            return ToolingIconResources.TryCreateBitmap(IconProvider.Icons8, icons8File, pixels);
        }

        string fileName = command switch
        {
            EditingCommand.Add => "list-add.png",
            EditingCommand.Remove => "list-remove.png",
            EditingCommand.Delete => "edit-delete.png",
            EditingCommand.Duplicate => "edit-copy.png",
            EditingCommand.Rename => "document-edit.png",
            EditingCommand.Replace => "edit-find-replace.png",
            EditingCommand.Prune => "edit-clear.png",
            EditingCommand.Apply => "dialog-ok-apply.png",
            EditingCommand.Cancel => "dialog-cancel.png",
            EditingCommand.Select => "edit-select.png",
            EditingCommand.Paint => "draw-brush.png",
            EditingCommand.Erase => "draw-eraser.png",
            EditingCommand.Fill => "fill-color.png",
            EditingCommand.Grid => "view-grid.png",
            EditingCommand.Properties => "document-properties.png",
            EditingCommand.Image => "insert-image.png",
            EditingCommand.Reload => "view-refresh.png",
            EditingCommand.Up => "go-up.png",
            EditingCommand.Down => "go-down.png",
            EditingCommand.Play => "media-playback-start.png",
            EditingCommand.Pause => "media-playback-pause.png",
            EditingCommand.Restart => "media-skip-backward.png",
            EditingCommand.Step => "media-skip-forward.png",
            EditingCommand.StateMachine => "system-run.png",
            EditingCommand.Stop => "media-playback-stop.png",
            EditingCommand.RotateLeft => "object-rotate-left.png",
            EditingCommand.RotateRight => "object-rotate-right.png",
            EditingCommand.FlipHorizontal => "object-flip-horizontal.png",
            EditingCommand.FlipVertical => "object-flip-vertical.png",
            EditingCommand.Show => "layer-visible-on.png",
            EditingCommand.Hide => "layer-visible-off.png",
            EditingCommand.Drag => "transform-move.png",
            EditingCommand.Color => "preferences-desktop-color.png",
            EditingCommand.Validate => "preflight-verifier.png",
            EditingCommand.Analyze => "edit-find.png",
            EditingCommand.Dependencies => "view-list-tree.png",
            EditingCommand.Reference => "emblem-symbolic-link.png",
            EditingCommand.Warning => "dialog-warning.png",
            EditingCommand.Plugin => "preferences-plugin.png",
            EditingCommand.Install => "archive-insert.png",
            EditingCommand.Uninstall => "archive-remove.png",
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };

        return ToolingIconResources.TryCreateBitmap(IconProvider.Oxygen, fileName, pixels);
    }

    /// <summary>Adds an editing command to a text toolbar, retaining the command label and action.</summary>
    public static ToolStripItem AddEditingButton(ToolStrip strip, string text, EditingCommand command, EventHandler click)
    {
        var item = strip.Items.Add(text, null, click);
        SetEditingGlyph(item, command, strip.ImageScalingSize.Width);
        return item;
    }

    /// <summary>Assigns owned artwork to an existing toolbar item without changing its action.</summary>
    public static void SetEditingGlyph(ToolStripItem item, EditingCommand command, int pixels = 16)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (CreateEditingBitmap(command, pixels) is not { } image)
            return;

        item.Image = image;
        item.Disposed += (_, _) => image.Dispose();
    }

    /// <summary>Assigns owned artwork to a standard button while retaining its text.</summary>
    public static void SetEditingGlyph(Button button, EditingCommand command)
    {
        ArgumentNullException.ThrowIfNull(button);

        if (CreateEditingBitmap(command, ToolbarSizing.Pixels(16, button.DeviceDpi)) is not { } image)
            return;

        button.Image = image;
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.ImageAlign = ContentAlignment.MiddleCenter;
        button.Disposed += (_, _) => image.Dispose();
    }
}
