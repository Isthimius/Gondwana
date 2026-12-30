using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private readonly Label _selectionLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
    private ToolStripControlHost? _selectionLabelHost;
    private ToolStripButton? _bulkUpdateButton;
    private Rectangle _selectedCells;
    internal Rectangle SelectedCells => _selectedCells;
    private SceneLayerDefinition? _gestureLayer;
    private SceneDefinition? _gestureDefinition;
    private SceneEditorTool _gestureTool;
    private Action<SceneLayerTileDefinition>? _gestureAssignment;
    private EditTransaction? _stroke;
    private readonly HashSet<Point> _visitedCells = [];
    private Point _selectionAnchor;
    private Point _activeGestureCell;
    private Rectangle _previousSelection;
    private Point _previousActiveCell;

    // Capture logical values, not borrowed preview sources: reloads must not redirect a stroke.
    private static Action<SceneLayerTileDefinition> FrameAssignment(FrameTag frame)
    {
        var definition = frame.Source.CreateFrame(frame.Region, frame.X, frame.Y);
        return FrameAssignment(definition);
    }

    private static Action<SceneLayerTileDefinition> FrameAssignment(SceneFrameDefinition frame) => tile =>
    {
        SetFrame(tile, frame);
        tile.AnimationKey = null;
        tile.StartAnimation = false;
    };

    private static void SetFrame(SceneLayerTileDefinition tile, SceneFrameDefinition frame) =>
        tile.Frame = new SceneFrameDefinition
        {
            Tilesheet = frame.Tilesheet,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        };

    private static Action<SceneLayerTileDefinition> AnimationAssignment(SceneAnimationSource source) =>
        AnimationAssignment(source.Definition.Key, source.FirstPreviewFrame());

    private static Action<SceneLayerTileDefinition> AnimationAssignment(string key, SceneFrameDefinition? frame)
    {
        return tile =>
        {
            tile.AnimationKey = key;
            tile.EnableAnimator = true;
            tile.StartAnimation = true;

            if (frame is not null)
                SetFrame(tile, frame);
        };
    }

    private Action<SceneLayerTileDefinition>? CapturePaintAssignment() => _paintSourceKind switch
    {
        PaintSourceKind.Frame when SelectedPaintFrame() is { } frame => FrameAssignment(frame),
        PaintSourceKind.Animation when SelectedPaintAnimation() is { } source => AnimationAssignment(source),
        _ => null
    };

    private static bool IsRectangle(SceneEditorTool tool) =>
        tool is SceneEditorTool.RectanglePaint or SceneEditorTool.RectangleErase;

    private bool BeginPreviewGesture(SceneLayerDefinition layer, int x, int y)
    {
        if (!Definition.Layers.Contains(layer) || !IsLayerVisibleInPreview(layer))
            return false;

        if (ActiveTool != SceneEditorTool.Select && !ReferenceEquals(layer, _selectedLayer))
            return false;

        SelectLayerNode(layer);
        _previousSelection = _selectedCells;
        _previousActiveCell = new((int)_tileX.Value, (int)_tileY.Value);
        SetSelectedTile(layer, x, y);
        bool painting = ActiveTool is SceneEditorTool.Paint or SceneEditorTool.RectanglePaint or SceneEditorTool.Fill;
        var assignment = painting ? CapturePaintAssignment() : null;

        if (ActiveTool == SceneEditorTool.Navigation)
            assignment = CaptureNavigationBrush();

        if (painting && assignment is null)
        {
            UpdatePaintSourceLabel();
            return false;
        }

        _preview.SampleStroke = ActiveTool is SceneEditorTool.Paint or SceneEditorTool.Erase or SceneEditorTool.Navigation;
        _preview.SingleCellGesture = ActiveTool == SceneEditorTool.Fill;
        _gestureTool = ActiveTool;
        _gestureLayer = layer;
        _gestureDefinition = Definition;
        _gestureAssignment = assignment;
        _selectionAnchor = _activeGestureCell = new(x, y);
        _visitedCells.Clear();
        _preview.NavigationStroke = _gestureTool == SceneEditorTool.Navigation ? _visitedCells : null;

        try
        {
            if (_preview.SampleStroke)
            {
                var description = _gestureTool switch
                {
                    SceneEditorTool.Navigation => "Paint navigation",
                    SceneEditorTool.Paint => "Paint stroke",
                    _ => "Erase stroke"
                };
                _stroke = Document.History.BeginTransaction(description);
            }

            return true;
        }
        catch
        {
            EndPreviewGesture(cancel: true);
            throw;
        }
    }

    private bool GestureTargetIsValid() => ReferenceEquals(Definition, _gestureDefinition) &&
                                           ReferenceEquals(_selectedLayer, _gestureLayer) &&
                                           _gestureLayer is { } layer &&
                                           Definition.Layers.Contains(layer) && IsLayerVisibleInPreview(layer);

    private void PreviewCellClicked(SceneLayerDefinition layer, int x, int y)
    {
        if (!GestureTargetIsValid())
        {
            _preview.CancelGesture();
            return;
        }

        if (!ReferenceEquals(layer, _gestureLayer) || x < 0 || y < 0 || x >= layer.Columns || y >= layer.Rows)
            return;

        if (_gestureTool == SceneEditorTool.Fill)
            return;

        _activeGestureCell = new(x, y);

        if (_gestureTool == SceneEditorTool.Select || IsRectangle(_gestureTool))
        {
            _selectedCells = Rectangle.FromLTRB(
                Math.Min(_selectionAnchor.X, x),
                Math.Min(_selectionAnchor.Y, y),
                Math.Max(_selectionAnchor.X, x) + 1,
                Math.Max(_selectionAnchor.Y, y) + 1);

            UpdateSelectionDisplay();
        }
        else if (_visitedCells.Add(new(x, y)))
        {
            if (_gestureTool is SceneEditorTool.Paint or SceneEditorTool.Navigation)
                Document.EditTile(
                    layer,
                    x,
                    y,
                    _gestureTool == SceneEditorTool.Navigation ? "Paint navigation" : "Assign source",
                    _gestureAssignment!);
            else
                Document.RemoveTile(layer, x, y);
        }
    }

    private void EndPreviewGesture(bool cancel)
    {
        var transaction = _stroke;
        var layer = _gestureLayer;
        bool selecting = _gestureTool == SceneEditorTool.Select || IsRectangle(_gestureTool);
        var assignment = _gestureAssignment;
        var tool = _gestureTool;
        bool valid = GestureTargetIsValid();
        _stroke = null;
        _gestureLayer = null;
        _gestureDefinition = null;
        _gestureAssignment = null;
        _preview.NavigationStroke = null;
        _visitedCells.Clear();

        try
        {
            if (!cancel && valid)
            {
                if (IsRectangle(tool) && layer is not null)
                    ApplyCells(
                        layer,
                        RectangleCells(_selectedCells),
                        (long)_selectedCells.Width * _selectedCells.Height,
                        tool == SceneEditorTool.RectangleErase,
                        assignment,
                        "Rectangle edit");
                else if (tool == SceneEditorTool.Fill && layer is not null)
                    FillCells(layer, _selectionAnchor, assignment!);

                transaction?.Commit();
            }
        }
        finally
        {
            transaction?.Dispose();

            if (!IsDisposed && !Disposing && layer is not null && ReferenceEquals(_selectedLayer, layer) &&
                Definition.Layers.Contains(layer))
            {
                if (cancel && selecting)
                    _selectedCells = _previousSelection;

                var cell = cancel ? _previousActiveCell : _activeGestureCell;

                SetSelectedTile(
                    layer,
                    cell.X,
                    cell.Y,
                    preserveSelection: selecting);
            }
        }
    }

    private void EditingContextChanging()
    {
        ClearResourceDrop();
        _preview.CancelGesture();
        _selectedCells = Rectangle.Empty;
        UpdateSelectionDisplay();
    }

    private void ClearMultiSelection()
    {
        _selectedCells = _selectedLayer is { Columns: > 0, Rows: > 0 }
            ? new Rectangle(
                (int)_tileX.Value,
                (int)_tileY.Value,
                1,
                1)
            : Rectangle.Empty;

        UpdateSelectionDisplay();
    }

    private void UpdateSelectionDisplay()
    {
        long count = (long)_selectedCells.Width * _selectedCells.Height;

        _selectionLabel.Text = count > 1
            ? $"{count} cells selected - Tile property fields edit the active cell only"
            : string.Empty;

        if (_selectionLabelHost is not null)
            _selectionLabelHost.Visible = count > 1;

        if (_bulkUpdateButton is not null)
            _bulkUpdateButton.Enabled = count > 1 && _selectedLayer is { } layer &&
                                        Definition.Layers.Contains(layer) && IsLayerVisibleInPreview(layer) &&
                                        layer.Tiles.Any(tile => _selectedCells.Contains(tile.X, tile.Y));

        _preview.SetSelectedCells(_selectedCells);
        RefreshSelectionPreview();
    }

    private void EditSelectedCells(bool erase)
    {
        _preview.CancelGesture();
        var layer = _selectedLayer;

        if (layer is null || !Definition.Layers.Contains(layer) || !IsLayerVisibleInPreview(layer))
            return;

        var cells = Rectangle.Intersect(
            _selectedCells,
            new Rectangle(
                0,
                0,
                layer.Columns,
                layer.Rows));

        if (cells.IsEmpty)
            return;

        var assignment = erase ? null : CapturePaintAssignment();

        if (!erase && assignment is null)
        {
            UpdatePaintSourceLabel();
            return;
        }

        ApplyCells(
            layer,
            RectangleCells(cells),
            (long)cells.Width * cells.Height,
            erase,
            assignment,
            erase ? "Erase selection" : "Paint selection");

        RefreshSelectionProperties();
    }
}
