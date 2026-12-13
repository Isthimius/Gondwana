using System.ComponentModel;
using System.ComponentModel.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Keeps native membership editing and ordering inside the scene's tracked collection edit.</summary>
internal sealed class SceneCollectionEditor(
    Type type,
    string title,
    SceneDocument document,
    SceneLayerDefinition? layer,
    SceneEditorControl? host) : CollectionEditor(type)
{
    internal bool IsEditing { get; private set; }

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        IsEditing = true;

        try
        {
            return base.EditValue(context, provider, value);
        }
        finally
        {
            IsEditing = false;
        }
    }

    protected override CollectionForm CreateCollectionForm()
    {
        var form = base.CreateCollectionForm();
        form.Text = title;
        form.ClientSize = form.LogicalToDeviceUnits(new Size(820, 540));
        var grid = Descendants(form).OfType<PropertyGrid>().Single();
        grid.HelpVisible = true;
        grid.PropertySort = PropertySort.Categorized;

        if (CollectionItemType == typeof(SpritePlacementDefinition))
            SceneEditorControl.AttachPlacementResetMenu(grid);

        ToolingAppearance.Apply(form);
        return form;
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    // Only the dialog sees these editable views. The scene retains its original model objects.
    private object Wrap(object item) => item switch
    {
        SceneLayerDefinition definition => new LayerMember(document, definition, host),
        SceneLayerTileDefinition tile when layer is not null => new TileMember(document, layer, tile),
        SpritePlacementDefinition placement when layer is not null =>
            new CollectionSpriteProperties(document, layer, placement, host, this),
        _ => item
    };

    private static object Unwrap(object item) => item switch
    {
        LayerMember member => member.Definition,
        TileMember tile => tile.Definition,
        CollectionSpriteProperties sprite => sprite.PlacementDefinition,
        _ => item
    };

    protected override object[] GetItems(object? editValue) => base.GetItems(editValue).Select(Wrap).ToArray();

    protected override object CreateInstance(Type itemType) => Wrap(base.CreateInstance(itemType));

    protected override object? SetItems(object? editValue, object[]? values) =>
        base.SetItems(editValue, values?.Select(Unwrap).ToArray());

    // WinForms uses this for both the member row and the heading, including after a rename.
    protected override string GetDisplayText(object? value) => value switch
    {
        LayerMember member => Identifier(member.ID, "(unnamed layer)"),
        TileMember { Definition: var tile } => MemberLabel(tile.Nickname, tile.Id, $"tile ({tile.X}, {tile.Y})"),
        CollectionSpriteProperties sprite => MemberLabel(sprite.Nickname, sprite.Id, sprite.TemplateKey ?? "sprite"),
        _ => base.GetDisplayText(value)
    };

    private sealed class LayerMember(SceneDocument document, SceneLayerDefinition definition, SceneEditorControl? host)
        : CustomTypeDescriptor(new ScenePropertyView(document, definition, host, staged: true))
    {
        internal SceneLayerDefinition Definition => definition;

        // CollectionEditor checks the CLR type for a writable property before using the instance descriptor.
        public string ID
        {
            get => definition.ID;
            set => definition.ID = value;
        }
    }

    private sealed class TileMember(SceneDocument document, SceneLayerDefinition layer, SceneLayerTileDefinition tile)
        : CustomTypeDescriptor(new ScenePropertyView(document, tile, staged: true, tileLayer: layer))
    {
        internal SceneLayerTileDefinition Definition => tile;

        public string? Nickname
        {
            get => tile.Nickname;
            set => tile.Nickname = value;
        }
    }

    private static string Identifier(string? name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name;

    private static string MemberLabel(string? nickname, Guid id, string fallback) =>
        $"{Identifier(nickname, fallback)} — {(id == Guid.Empty ? "(no ID)" : id.ToString())}";
}

/// <summary>Collection members retain editable placement identity and use the placement inspector's effective values and resets.</summary>
[TypeDescriptionProvider(typeof(CollectionSpriteTypeProvider))]
internal sealed class CollectionSpriteProperties : SpritePlacementProperties
{
    private readonly SceneDocument _document;
    private readonly SceneEditorControl? _host;
    private readonly SceneCollectionEditor _editor;
    internal bool IsEditing => _editor.IsEditing;

    internal CollectionSpriteProperties(SceneDocument document, SceneLayerDefinition layer, SpritePlacementDefinition placement,
        SceneEditorControl? host, SceneCollectionEditor editor) : base(document, layer, placement, null, staged: true)
    {
        _document = document;
        _host = host;
        _editor = editor;
        Visuals = host;
        ResolveTemplate();
    }

    [Category("Identity")]
    [Description("Persistent ID of this sprite placement. An empty ID lets the runtime generate one.")]
    [ReadOnly(false)]
    public new Guid Id
    {
        get => PlacementDefinition.Id;
        set => PlacementDefinition.Id = value;
    }

    [Category("Identity")]
    [Description("GSPR template whose defaults this sprite uses. Pick a scene template or enter a runtime-registered key. Explicit placement overrides are kept.")]
    [ReadOnly(false)]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(TemplateKeyConverter))]
    public new string? TemplateKey
    {
        get => PlacementDefinition.TemplateKey;
        set
        {
            PlacementDefinition.TemplateKey = value;
            ResolveTemplate();
        }
    }

    private void ResolveTemplate()
    {
        var source = _host?.ContentTemplate(TemplateKey);
        RefreshTemplate(source?.Template, source?.Address);
    }

    internal sealed class TemplateKeyConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            var member = context?.Instance switch
            {
                CollectionSpriteProperties sprite => sprite,
                object[] selection => selection.OfType<CollectionSpriteProperties>().FirstOrDefault(),
                _ => null
            };
            return new(member is null ? Array.Empty<string>() : member._document.Definition.SpriteSources
                .Select(source => source.TemplateKey).Append(member.TemplateKey)
                .Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase).ToArray());
        }
    }
}

internal sealed class CollectionSpriteTypeProvider() : TypeDescriptionProvider(TypeDescriptor.GetProvider(typeof(SpritePlacementProperties)))
{
    public override ICustomTypeDescriptor GetTypeDescriptor(Type objectType, object? instance) =>
        new MemberDescriptor(base.GetTypeDescriptor(objectType, instance)!);

    private sealed class MemberDescriptor(ICustomTypeDescriptor parent) : CustomTypeDescriptor(parent)
    {
        public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

        public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => new(
            base.GetProperties(attributes).Cast<PropertyDescriptor>()
                .Where(property => property.Name != nameof(SpritePlacementProperties.Layer))
                .Select(property => property.Category is "Identity" or "Placement" ? property :
                    TypeDescriptor.CreateProperty(typeof(CollectionSpriteProperties), property, new CategoryAttribute("Overrides")))
                .ToArray(), readOnly: true);
    }
}
