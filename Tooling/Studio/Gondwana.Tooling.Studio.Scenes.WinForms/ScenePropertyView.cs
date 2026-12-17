using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Intercepts model writes before PropertyGrid overwrites values, including modal collection edits.</summary>
internal sealed class ScenePropertyView(SceneDocument document, object model, SceneEditorControl? host = null, bool staged = false,
    SceneLayerDefinition? tileLayer = null) : CustomTypeDescriptor
{
    [Category("Content")]
    [Description("Animation cycles assigned to tiles and sprites on this layer, including cycles inherited from sprite templates.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Editor(typeof(LayerAnimationsEditor), typeof(UITypeEditor))]
    public LayerAnimations Animations => new((SceneLayerDefinition)model, host);

    public override object GetPropertyOwner(PropertyDescriptor? pd) => pd?.Name == nameof(Animations) ? this : model;
    public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes)
    {
        var fields = TypeDescriptor.GetProperties(model, attributes).Cast<PropertyDescriptor>()
            .Select(p => (PropertyDescriptor)new Field(document, model, p, host, staged, tileLayer)).ToList();

        if (model is SceneLayerDefinition && TypeDescriptor.GetProperties(typeof(ScenePropertyView), attributes)[nameof(Animations)] is { } animations)
        {
            int spritesIndex = fields.FindIndex(field => field.Name == nameof(SceneLayerDefinition.Sprites));
            fields.Insert(spritesIndex < 0 ? fields.Count : spritesIndex, animations);
        }

        return new(fields.ToArray(), readOnly: true);
    }

    private sealed class Field(SceneDocument document, object model, PropertyDescriptor inner, SceneEditorControl? host, bool staged,
        SceneLayerDefinition? tileLayer)
        : PropertyDescriptor(inner)
    {
        private readonly string? _sourceTitle = inner.Name switch
        {
            nameof(SceneDefinition.TilesheetSources) => "Tilesheet sources",
            nameof(SceneDefinition.AnimationSources) => "Animation sources",
            nameof(SceneDefinition.SpriteSources) => "Sprite sources",
            _ => null
        };

        public override Type ComponentType => inner.ComponentType;
        public override Type PropertyType => inner.PropertyType;
        public override bool IsReadOnly => inner.IsReadOnly || Name == "Source" || _sourceTitle is not null;
        public override TypeConverter Converter =>
            Name is nameof(SceneLayerDefinition.DefaultTileCollisionProfile) or nameof(SceneLayerTileDefinition.CollisionProfileName)
                ? new SceneProfileConverter(document.Definition, tileLayer) : inner.Converter;
        public override object? GetValue(object? component) => inner.GetValue(model);

        public override void SetValue(object? component, object? value)
        {
            if (IsReadOnly)
                return;

            if (tileLayer is not null && Name == nameof(SceneLayerTileDefinition.CollisionProfileName) && value is "")
                value = null;

            void Apply()
            {
                if (model is SceneLayerTileDefinition tile && tileLayer is not null)
                    SceneDocument.ApplyTileEdit(tileLayer, tile, target => inner.SetValue(target, value));
                else
                    inner.SetValue(model, value);
            }

            if (staged)
                Apply();
            else
                document.Edit(model, "Change " + DisplayName, Apply);
        }

        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override bool ShouldSerializeValue(object component) => inner.ShouldSerializeValue(model);

        public override object? GetEditor(Type editorBaseType)
        {
            if (editorBaseType == typeof(UITypeEditor) && _sourceTitle is not null)
                return new SceneSourceCollectionViewer(_sourceTitle);

            if (editorBaseType == typeof(UITypeEditor) && !IsReadOnly)
            {
                if (Name is nameof(SceneDefinition.CollisionGroups) or nameof(SceneDefinition.CollisionProfiles))
                    return new SceneCollisionEditor(document, host, Name == nameof(SceneDefinition.CollisionProfiles));

                string? title = Name switch
                {
                    nameof(SceneDefinition.Layers) => "Scene layers",
                    nameof(SceneLayerDefinition.Tiles) => "Tiles",
                    nameof(SceneLayerDefinition.Sprites) => "Sprite placements",
                    _ => null
                };

                if (title is not null)
                {
                    var collection = new SceneCollectionEditor(PropertyType, title, document, model as SceneLayerDefinition, host);
                    return new TrackedEditor(staged ? null : document, model, inner, collection);
                }
            }

            var editor = inner.GetEditor(editorBaseType);
            return editor is UITypeEditor ui && !IsReadOnly && !staged ? new TrackedEditor(document, model, inner, ui) : editor;
        }
    }

    private sealed class TrackedEditor(
        SceneDocument? document,
        object model,
        PropertyDescriptor property,
        UITypeEditor inner) : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) =>
            inner.GetEditStyle(context);

        public override bool IsDropDownResizable => inner.IsDropDownResizable;

        public override bool GetPaintValueSupported(ITypeDescriptorContext? context) =>
            inner.GetPaintValueSupported(context);

        public override void PaintValue(PaintValueEventArgs e) => inner.PaintValue(e);

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            using var transaction = document?.History.BeginTransaction("Edit " + property.DisplayName);
            var snapshot = new ModelSnapshot(value);
            var service = new EditorServices(provider);

            try
            {
                // A nested dialog returns a new list so WinForms marks the parent layer
                // as edited. The outer Layers snapshot owns its members and undo history.
                object? input = document is null ? value switch
                {
                    List<SceneLayerTileDefinition> tiles => tiles.ToList(),
                    List<SpritePlacementDefinition> sprites => sprites.ToList(),
                    _ => value
                } : value;
                var edited = inner.EditValue(context, service, input);

                if (service.Cancelled)
                {
                    snapshot.Restore();
                    return value;
                }

                document?.RecordCollectionEdit(snapshot, "Edit " + property.DisplayName);
                document?.Edit(model, "Change " + property.DisplayName, () => property.SetValue(model, edited));
                transaction?.Commit();
                return edited;
            }
            catch
            {
                snapshot.Restore();
                throw;
            }
        }
    }

    private sealed class EditorServices(IServiceProvider provider) : IServiceProvider, IWindowsFormsEditorService
    {
        public bool Cancelled { get; private set; }

        private IWindowsFormsEditorService Inner =>
            (IWindowsFormsEditorService)provider.GetService(typeof(IWindowsFormsEditorService))!;

        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService)
            ? this
            : provider.GetService(serviceType);

        public void CloseDropDown() => Inner.CloseDropDown();
        public void DropDownControl(Control? control) => Inner.DropDownControl(control);

        public DialogResult ShowDialog(Form dialog)
        {
            var result = Inner.ShowDialog(dialog);
            Cancelled = result != DialogResult.OK;
            return result;
        }
    }
}
