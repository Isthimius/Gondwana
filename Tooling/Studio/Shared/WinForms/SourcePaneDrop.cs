using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Handles source-only drops on definition browsers without selecting or assigning a frame.</summary>
internal static class SourcePaneDrop
{
    internal static void Attach(
        Control browser,
        AssetTypes type,
        AssetPackageCatalog packages,
        Func<Func<bool>> captureTarget,
        Func<ResourceAddress, AuthoringResourceResolver, Func<bool>, bool> import,
        Action<string?> reportError,
        Func<ResourceDragData, bool>? sourceIsCurrent = null,
        bool acceptsWholeFile = false)
    {
        Wire(browser);

        void Wire(Control surface)
        {
            ResourceDragData? hovering = null;
            Func<bool>? targetCurrent = null;
            surface.AllowDrop = true;
            surface.DragEnter += (_, e) =>
            {
                hovering = null;
                targetCurrent = null;
                e.Effect = DragDropEffects.None;

                if (Read(e) is not { } data)
                    return;

                try
                {
                    var current = captureTarget();
                    data.BeginRead();

                    if (!current() || sourceIsCurrent?.Invoke(data) == false || !Inside(e))
                        return;

                    hovering = data;
                    targetCurrent = current;
                    reportError(null);
                    e.Effect = DragDropEffects.Copy;
                }
                catch (Exception ex) when (IsDropError(ex))
                {
                    reportError(ex.Message);
                }
            };

            surface.DragOver += (_, e) =>
                e.Effect = hovering is not null && hovering.Matches(Read(e)) &&
                           targetCurrent?.Invoke() == true && sourceIsCurrent?.Invoke(hovering) != false && Inside(e)
                    ? DragDropEffects.Copy
                    : DragDropEffects.None;

            surface.DragLeave += (_, _) =>
            {
                hovering = null;
                targetCurrent = null;
            };

            surface.DragDrop += (_, e) =>
            {
                var data = hovering;
                var current = targetCurrent;
                hovering = null;
                targetCurrent = null;
                e.Effect = DragDropEffects.None;

                if (data is null || current is null || !data.Matches(Read(e)) || !current() ||
                    sourceIsCurrent?.Invoke(data) == false || !Inside(e))
                    return;

                try
                {
                    var reads = data.BeginRead();
                    var resolver = new AuthoringResourceResolver(packages, reads.Observe);
                    var address = data switch
                    {
                        _ when acceptsWholeFile && data.Address.Member is null => data.Address,
                        ResourceDragData<TilesheetFrameDrag> tilesheet => tilesheet.ResolveMember(surface, resolver),
                        ResourceDragData<AnimationDrag> animation => animation.Resolve(surface, resolver)?.Address,
                        ResourceDragData<SpriteTemplateDrag> sprite => sprite.Resolve(surface, resolver)?.Address,
                        _ => null
                    };

                    if (address is null || !Ready())
                        return;

                    if (import(address, resolver, Ready))
                    {
                        e.Effect = DragDropEffects.Copy;
                        reportError(null);
                    }

                    bool Ready()
                    {
                        reads.Verify();
                        return current() && sourceIsCurrent?.Invoke(data) != false && Inside(e);
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex) when (IsDropError(ex))
                {
                    reportError(ex.Message);
                }
            };

            foreach (Control child in surface.Controls)
                Wire(child);

            bool Inside(DragEventArgs e) => !surface.IsDisposed && !surface.Disposing &&
                surface.Enabled && surface.Visible &&
                surface.ClientRectangle.Contains(surface.PointToClient(new Point(e.X, e.Y)));
        }

        ResourceDragData? Read(DragEventArgs e)
        {
            if ((e.AllowedEffect & DragDropEffects.Copy) == 0 ||
                ResourceDragData.Read(e.Data) is not { } data || data.Address.Location.AssetType != type)
                return null;

            return (type, data) switch
            {
                (AssetTypes.TilesheetDefinition, ResourceDragData<TilesheetFrameDrag>) => data,
                (AssetTypes.AnimationDefinition, ResourceDragData<AnimationDrag>) => data,
                (AssetTypes.SpriteDefinition, ResourceDragData<SpriteTemplateDrag>) => data,
                _ => null
            };
        }
    }

    private static bool IsDropError(Exception ex) => ex is IOException or InvalidDataException
        or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException;
}
