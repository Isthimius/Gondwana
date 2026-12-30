using System.ComponentModel;
using System.Reflection;
using Gondwana.Drawing;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Navigation;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

internal enum Inheritance
{
    /// <summary>
    /// Uses the region default instead of a frame override.
    /// </summary>
    InheritRegion,

    /// <summary>
    /// Uses a frame-specific value instead of the region default.
    /// </summary>
    Override
}

internal enum FrameCollisionChoice
{
    /// <summary>
    /// Uses the region default instead of a frame override.
    /// </summary>
    InheritRegion,

    /// <summary>
    /// Disables collision for this frame.
    /// </summary>
    None,

    /// <summary>
    /// Treats the frame as a blocking collider.
    /// </summary>
    Blocking,

    /// <summary>
    /// Treats the frame as a non-blocking collision trigger.
    /// </summary>
    Trigger
}

/// <summary>Scalar property-grid adapters mutate the original model, including boxed value types.</summary>
internal sealed class PropertyFields : CustomTypeDescriptor
{
    private readonly List<PropertyDescriptor> _fields = [];
    private readonly TilesheetDocument? _document;

    public PropertyFields(TilesheetDocument? document = null) => _document = document;

    private void Edit(
        object model,
        string name,
        Action change,
        Action changed)
    {
        if (_document is not null)
            _document.Edit(model, "Change " + name, change);
        else
        {
            change();
            changed();
        }
    }

    /// <inheritdoc/>
    public override PropertyDescriptorCollection GetProperties() => new(_fields.ToArray());

    /// <inheritdoc/>
    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => GetProperties();

    /// <inheritdoc/>
    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;

    /// <summary>Adds a callback-backed property descriptor to the grid.</summary>
    /// <typeparam name="T">The property's value type.</typeparam>
    /// <param name="name">Property name displayed in the grid.</param>
    /// <param name="category">Grid category grouping the property.</param>
    /// <param name="get">Callback reading the current value.</param>
    /// <param name="set">Callback assigning a value, or null for a read-only property.</param>
    /// <param name="description">Help text displayed when the property is selected.</param>
    public void Add<T>(
        string name,
        string category,
        Func<T> get,
        Action<T>? set = null,
        string description = "")
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException($"Missing help text for {name}.", nameof(description));

        _fields.Add(
            new Field<T>(
                name,
                category,
                get,
                set,
                description));
    }

    /// <summary>Adds writable scalar properties and writable integer components of value-type properties using reflection.</summary>
    /// <param name="model">The original object to read and mutate.</param>
    /// <param name="changed">Callback invoked after writing a property.</param>
    /// <param name="excluded">Top-level property names to omit, matched case-sensitively.</param>
    public void AddModel(object model, Action changed, params string[] excluded)
    {
        var properties = model.GetType().GetProperties().Where(p => p.CanWrite && !excluded.Contains(p.Name));

        if (model is TilesheetRegionDefinition)
        {
            string[] ordered =
            [
                "Name", "Area", "TileSize", "RegionMargin", "Overhang", "TilePadding",
                "CollisionType", "CollisionAdjust", "Navigation"
            ];

            properties = properties.OrderBy(p =>
            {
                int position = Array.IndexOf(ordered, p.Name);
                return position < 0 ? int.MaxValue : position;
            });
        }

        foreach (var property in properties)
        {
            if (model is TilesheetRegionDefinition region && property.Name == nameof(region.Navigation))
            {
                AddNavigation(
                    () => region.Navigation,
                    value => Edit(region, "region navigation", () => region.Navigation = value, changed));

                continue;
            }

            // Group the region's metadata by purpose instead of giving each field its own heading.
            string? category = model is TilesheetRegionDefinition
                ? property.Name switch
                {
                    // WinForms orders category headings alphabetically; a leading space puts
                    // identity first without adding a separate PropertyGrid or changing its label.
                    nameof(TilesheetRegionDefinition.Name) => " Region",
                    nameof(TilesheetRegionDefinition.Area) or nameof(TilesheetRegionDefinition.TileSize)
                        or nameof(TilesheetRegionDefinition.TilePadding)
                        or nameof(TilesheetRegionDefinition.RegionMargin)
                        or nameof(TilesheetRegionDefinition.Overhang) => "Geometry",
                    nameof(TilesheetRegionDefinition.CollisionAdjust)
                        or nameof(TilesheetRegionDefinition.CollisionType) => "Collision",
                    _ => null
                }
                : null;

            if (model is TilesheetRegionDefinition && property.Name is
                    nameof(TilesheetRegionDefinition.Area) or
                    nameof(TilesheetRegionDefinition.TileSize) or
                    nameof(TilesheetRegionDefinition.TilePadding) or
                    nameof(TilesheetRegionDefinition.RegionMargin) or
                    nameof(TilesheetRegionDefinition.Overhang) or
                    nameof(TilesheetRegionDefinition.CollisionAdjust))
            {
                // Use editable, expandable parent values so related components stay together.
                // The reflected setter writes the complete value type back to the model,
                // preserving document history and property-grid child edits.
                AddReflected(
                    model,
                    [property],
                    changed,
                    category);
            }
            else if (property.PropertyType == typeof(string) || property.PropertyType.IsPrimitive ||
                     property.PropertyType.IsEnum)
                AddReflected(
                    model,
                    [property],
                    changed,
                    category);
            else if (property.PropertyType.IsValueType)
                foreach (var child in property.PropertyType.GetProperties()
                             .Where(p => p.CanWrite && p.PropertyType == typeof(int)))
                    AddReflected(
                        model,
                        [property, child],
                        changed,
                        category);
        }
    }

    // Null fields inherit separately. Avoid filling in defaults on read, or an
    // edit to cost alone would silently lock the terrain and allowed directions.
    private void AddNavigation(
        Func<NavigationSettings?> read,
        Action<NavigationSettings?> write,
        NavigationSettings? region = null)
    {
        NavigationSettings Current() => read() ?? new NavigationSettings();

        void Save(NavigationSettings settings)
        {
            write(settings == new NavigationSettings() ? null : settings);
        }

        var inherited = NavigationSettings.Resolve(null, null, region);
        var terrain = string.IsNullOrEmpty(inherited.Terrain) ? "no terrain" : inherited.Terrain;

        Add(
            "Terrain",
            "Navigation",
            () => read()?.Terrain ?? string.Empty,
            value => Save(Current() with { Terrain = string.IsNullOrWhiteSpace(value) ? null : value.Trim() }),
            $"Terrain name for navigation profiles. Blank inherits {terrain}.");

        Add(
            "Walkable",
            "Navigation",
            () => read()?.Walkable,
            value => Save(Current() with { Walkable = value }),
            $"Allow movement through this cell. Blank inherits {inherited.Walkable}.");

        Add(
            "TraversalCost",
            "Navigation",
            () => read()?.TraversalCost,
            value => Save(Current() with { TraversalCost = value }),
            $"Cost of entering a cell, at least 1. Blank inherits {inherited.TraversalCost}.");

        Add(
            "Entry",
            "Navigation",
            () => read()?.Entry,
            value => Save(Current() with { Entry = value }),
            $"Allowed arrival sides, e.g. W for travel east or N, S for either vertical side. Blank inherits {inherited.Entry}.");

        Add(
            "Exit",
            "Navigation",
            () => read()?.Exit,
            value => Save(Current() with { Exit = value }),
            $"Allowed departure sides, e.g. E for travel east or All for any direction. Blank inherits {inherited.Exit}.");
    }

    private void AddReflected(
        object model,
        PropertyInfo[] path,
        Action changed,
        string? category = null)
    {
        var leaf = path[^1];

        object? Read()
        {
            object? value = model;

            foreach (var p in path)
                value = p.GetValue(value);

            return value;
        }

        void Write(object? value)
        {
            Edit(
                model,
                string.Join(".", path.Select(p => p.Name)),
                () =>
                {
                    if (path.Length == 1)
                        leaf.SetValue(model, value);
                    else
                    {
                        var boxed = path[0].GetValue(model)!;
                        leaf.SetValue(boxed, value);
                        path[0].SetValue(model, boxed);
                    }
                },
                changed);
        }

        _fields.Add(
            new ReflectedField(
                string.Join(".", path.Select(p => p.Name)),
                category ?? path[0].Name,
                leaf.PropertyType,
                Read,
                Write,
                DescribeReflected(path)));
    }

    private static string DescribeReflected(PropertyInfo[] path)
    {
        string? parentDescription = path[0].GetCustomAttribute<DescriptionAttribute>()?.Description;

        if (path.Length == 1)
            return parentDescription ?? throw new InvalidOperationException($"Missing help text for {path[0].Name}.");

        string edge = path[^1].Name.ToLowerInvariant();

        return path[0].Name switch
        {
            "Area" => path[^1].Name switch
            {
                "X" => "Horizontal source-image pixel position of the region's left edge.",
                "Y" => "Vertical source-image pixel position of the region's top edge.",
                "Width" => "Width of the source-image region rectangle in pixels.",
                "Height" => "Height of the source-image region rectangle in pixels.",
                _ => throw new InvalidOperationException($"Unexpected Area component: {edge}.")
            },
            "TileSize" => $"Frame {edge} in source-image pixels; changing this adjusts the frame grid.",
            "RegionMargin" => $"Unused {edge}-edge margin between the region rectangle and the frame grid, in pixels.",
            "TilePadding" =>
                $"Unused {edge}-edge padding around each frame; adjacent frames include both adjoining padding edges.",
            "Overhang" => $"Amount of artwork extending beyond the logical tile on its {edge} side, in pixels.",
            "CollisionAdjust" =>
                $"Collision-box inset on the {edge} edge, in pixels. Positive shrinks; negative expands.",
            _ => parentDescription ??
                 throw new InvalidOperationException($"Missing help text for {path[0].Name}.{path[^1].Name}.")
        };
    }

    /// <summary>
    /// Builds property descriptors for a tilesheet definition.
    /// </summary>
    /// <param name="document">The document displayed or edited by the control.</param>
    /// <param name="changed">The callback invoked when a property changes.</param>
    /// <param name="imageSize">The source image dimensions in pixels, or <c>null</c> if unavailable.</param>
    /// <returns>The property descriptors for the tilesheet definition.</returns>
    public static PropertyFields Definition(
        TilesheetDocument document,
        Action changed,
        System.Drawing.Size? imageSize = null)
    {
        var model = document.Definition;
        var fields = new PropertyFields(document);

        fields.Add(
            "Name",
            "Definition",
            () => model.Name,
            v => document.Edit(model, "Rename tilesheet", () => model.Name = v),
            "Logical tilesheet name referenced by animations, scenes, and sprites.");

        fields.Add(
            "Image Size",
            "Definition",
            () => imageSize ?? System.Drawing.Size.Empty,
            description:
            "Dimensions of the decoded backing bitmap in source-image pixels; read-only. Zero means no image preview is available.");

        fields.Add(
            "PremultiplyAlpha",
            "Definition",
            () => model.PremultiplyAlpha,
            v => document.Edit(model, "Change alpha premultiplication", () => model.PremultiplyAlpha = v),
            "Multiply color channels by alpha when preparing tilesheet imagery for blending. Masking is configured separately and takes precedence at runtime when enabled.");

        fields.Add(
            "Image.FilePath",
            "Image",
            () => model.Image?.FilePath ?? "",
            v => document.SetImage(v),
            "Relative to the GTS directory. Editing this switches to a loose image source.");

        fields.Add(
            "Source.Kind",
            "Provenance (read only)",
            () => model.Source.Kind,
            description: "Read-only origin type for this tilesheet definition (loose or packed).");

        fields.Add(
            "Source.GtsFilePath",
            "Provenance (read only)",
            () => model.Source.GtsFilePath ?? "",
            description: "Original GTS document path, if loaded from a loose file; read-only.");

        fields.Add(
            "Source.AssetsFilePath",
            "Provenance (read only)",
            () => model.Source.AssetsFilePath ?? "",
            description: "Source GAF package path when this definition was loaded from a packed entry; read-only.");

        fields.Add(
            "Source.AssetEntryName",
            "Provenance (read only)",
            () => model.Source.AssetEntryName ?? "",
            description: "Name of this definition inside the source GAF package; read-only.");

        fields.Add(
            "Mask enabled",
            "Mask",
            () => model.Mask is not null,
            v => document.Edit(model, "Change masking", () => model.Mask = v ? model.Mask ?? new() : null),
            "Enable color-key masking. Choose an RGB color below; alpha is stored but ignored during runtime matching.");

        if (model.Mask is { } mask)
        {
            fields.Add(
                "Color",
                "Mask",
                () => new MaskRgba(mask.Red, mask.Green, mask.Blue, mask.Alpha),
                color => document.Edit(
                    mask,
                    "Change mask color",
                    () =>
                    {
                        mask.Red = color.Red;
                        mask.Green = color.Green;
                        mask.Blue = color.Blue;
                        mask.Alpha = color.Alpha;
                    }),
                "Color components stored for transparency masking. Expand to edit Red, Green, Blue, and Alpha; runtime matching uses only RGB.");

            fields.Add(
                "Tolerance",
                "Mask",
                () => mask.Tolerance,
                value => document.Edit(mask, "Change mask tolerance", () => mask.Tolerance = value),
                "Maximum allowed difference per RGB component when matching the mask color; 0 requires an exact match.");
        }

        return fields;
    }

    /// <summary>Builds frame property descriptors, creating an override entry only when a value is edited.</summary>
    /// <param name="document">Document used to find or create the frame override.</param>
    /// <param name="region">Region providing inherited collision and navigation defaults.</param>
    /// <param name="x">Zero-based frame column.</param>
    /// <param name="y">Zero-based frame row.</param>
    /// <param name="changed">Callback responsible for notifying the editor of a mutation.</param>
    /// <returns>Property descriptors reading the frame override or inherited region values.</returns>
    public static PropertyFields Frame(
        TilesheetDocument document,
        TilesheetRegionDefinition region,
        int x,
        int y,
        Action changed)
    {
        var fields = new PropertyFields(document);
        TilesheetFrameDefinition? Current() => document.FindFrame(region, x, y);

        fields.Add(
            "XTile",
            " Coordinates (read only)",
            () => x,
            description: "Zero-based frame column within this region; read-only.");

        fields.Add(
            "YTile",
            " Coordinates (read only)",
            () => y,
            description: "Zero-based frame row within this region; read-only.");

        fields.Add(
            "CollisionAdjust mode",
            "Collision",
            () => Current()?.CollisionAdjust is null ? Inheritance.InheritRegion : Inheritance.Override,
            v => document.EditFrame(
                region,
                x,
                y,
                "Change frame collision insets",
                frame => frame.CollisionAdjust =
                    v == Inheritance.InheritRegion ? null : frame.CollisionAdjust ?? region.CollisionAdjust),
            "InheritRegion uses the region collision insets. Override stores separate insets for this frame.");

        fields.Add(
            "CollisionType",
            "Collision",
            () => Current()?.CollisionType is { } t
                ? Enum.Parse<FrameCollisionChoice>(t.ToString())
                : FrameCollisionChoice.InheritRegion,
            v => document.EditFrame(
                region,
                x,
                y,
                "Change frame collision type",
                frame => frame.CollisionType = v == FrameCollisionChoice.InheritRegion
                    ? null
                    : Enum.Parse<TileCollisionType>(v.ToString())),
            "Choose inherited region behavior, None for no collider, Blocking, or Trigger for non-blocking contact.");

        foreach (string edge in new[] { "Top", "Right", "Bottom", "Left" })
        {
            var property = typeof(CollisionAdjust).GetProperty(edge)!;
            bool inherited = Current()?.CollisionAdjust is null;

            fields.Add(
                property.Name,
                "Collision",
                () => (int)property.GetValue(Current()?.CollisionAdjust ?? region.CollisionAdjust)!,
                inherited
                    ? null
                    : v =>
                    {
                        object boxed = Current()!.CollisionAdjust!.Value;
                        property.SetValue(boxed, v);

                        document.EditFrame(
                            region,
                            x,
                            y,
                            "Change frame collision inset",
                            frame => frame.CollisionAdjust = (CollisionAdjust)boxed);
                    },
                inherited
                    ? $"Collision inset on the {property.Name.ToLowerInvariant()} side; inherited from the region. Select Override to edit."
                    : $"Collision inset on the {property.Name.ToLowerInvariant()} side. Positive shrinks the box; negative expands it.");
        }

        fields.AddNavigation(
            () => Current()?.Navigation,
            value => document.EditFrame(
                region,
                x,
                y,
                "Change frame navigation",
                frame => frame.Navigation = value),
            region.Navigation);

        return fields;
    }

    private sealed class Field<T>(
        string name,
        string category,
        Func<T> get,
        Action<T>? set,
        string description)
        : PropertyDescriptor(name, AttributesFor(category, description))
    {
        private static Attribute[] AttributesFor(string category, string description)
        {
            List<Attribute> attributes = [new CategoryAttribute(category), new DescriptionAttribute(description)];

            if (typeof(T) == typeof(MaskRgba))
            {
                // The property descriptors also compile into platform-neutral Gondwana.Tests.
                // Resolve the Windows editor only when the UI assembly is available.
                var editorType = Type.GetType(
                    "Gondwana.Tooling.Studio.Tilesheets.WinForms.MaskColorEditor, Gondwana.Tooling.Studio.Tilesheets.WinForms",
                    throwOnError: false);

                if (editorType?.BaseType is { } editorBaseType)
                    attributes.Add(new EditorAttribute(editorType, editorBaseType));
            }

            if (typeof(T) == typeof(MaskRgba))
                attributes.Add(new TypeConverterAttribute(typeof(MaskRgbaConverter)));

            return [.. attributes];
        }

        /// <inheritdoc/>
        public override Type ComponentType => typeof(PropertyFields);

        /// <inheritdoc/>
        public override Type PropertyType => typeof(T);

        /// <inheritdoc/>
        public override bool IsReadOnly => set is null;

        /// <inheritdoc/>
        public override object? GetValue(object? component) => get();

        /// <inheritdoc/>
        public override void SetValue(object? component, object? value) => set?.Invoke((T)value!);

        /// <inheritdoc/>
        public override bool CanResetValue(object component) => false;

        /// <inheritdoc/>
        public override void ResetValue(object component) { }

        /// <inheritdoc/>
        public override bool ShouldSerializeValue(object component) => false;
    }

    private sealed class ReflectedField(
        string name,
        string category,
        Type type,
        Func<object?> get,
        Action<object?> set,
        string description)
        : PropertyDescriptor(
            name,
            AttributesFor(
                name,
                category,
                type,
                description))
    {
        private static Attribute[] AttributesFor(
            string name,
            string category,
            Type type,
            string description)
        {
            string displayName = name switch
            {
                nameof(TilesheetRegionDefinition.RegionMargin) => "Margin",
                nameof(TilesheetRegionDefinition.TilePadding) => "Padding",
                _ => category == "Geometry" ? name : name.Split('.').Last()
            };

            List<Attribute> attributes =
            [
                new CategoryAttribute(category),
                new DisplayNameAttribute(displayName),
                new DescriptionAttribute(description)
            ];

            if (type == typeof(Spacing))
                attributes.Add(new TypeConverterAttribute(typeof(SpacingConverter)));
            else if (type == typeof(CollisionAdjust))
                attributes.Add(new TypeConverterAttribute(typeof(GtsCollisionAdjustConverter)));
            else if (type == typeof(System.Drawing.Rectangle))
                attributes.Add(new TypeConverterAttribute(typeof(RegionAreaConverter)));

            return [.. attributes];
        }

        /// <inheritdoc/>
        public override Type ComponentType => typeof(PropertyFields);

        /// <inheritdoc/>
        public override Type PropertyType => type;

        /// <inheritdoc/>
        public override bool IsReadOnly => false;

        /// <inheritdoc/>
        public override object? GetValue(object? component) => get();

        /// <inheritdoc/>
        public override void SetValue(object? component, object? value) => set(value);

        /// <inheritdoc/>
        public override bool CanResetValue(object component) => false;

        /// <inheritdoc/>
        public override void ResetValue(object component) { }

        /// <inheritdoc/>
        public override bool ShouldSerializeValue(object component) => false;
    }

    /// <summary>RGBA components that do not expose framework named colors in the grid.</summary>
    internal struct MaskRgba(byte red, byte green, byte blue, byte alpha)
    {
        [Description("Red component (0 to 255) of the color matched for transparency masking.")]
        public byte Red { get; set; } = red;

        [Description("Green component (0 to 255) of the color matched for transparency masking.")]
        public byte Green { get; set; } = green;

        [Description("Blue component (0 to 255) of the color matched for transparency masking.")]
        public byte Blue { get; set; } = blue;

        [Description("Stored alpha component (0 to 255); runtime mask matching uses only RGB and ignores alpha.")]
        public byte Alpha { get; set; } = alpha;
    }

    /// <summary>Reconstructs the RGBA value when an expanded byte component changes.</summary>
    internal sealed class MaskRgbaConverter : ExpandableObjectConverter
    {
        public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

        public override PropertyDescriptorCollection GetProperties(
            ITypeDescriptorContext? context,
            object? value,
            Attribute[]? attributes)
        {
            var properties = TypeDescriptor.GetProperties(typeof(MaskRgba), attributes ?? []);

            return new PropertyDescriptorCollection(
                new[] { "Red", "Green", "Blue", "Alpha" }.Select(name =>
                    TypeDescriptor.CreateProperty(
                        typeof(MaskRgba),
                        properties[name]!,
                        NotifyParentPropertyAttribute.Yes)).ToArray(),
                true);
        }

        public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

        public override object CreateInstance(ITypeDescriptorContext? context, System.Collections.IDictionary values) =>
            new MaskRgba(
                (byte)values["Red"]!,
                (byte)values["Green"]!,
                (byte)values["Blue"]!,
                (byte)values["Alpha"]!);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object? ConvertTo(
            ITypeDescriptorContext? context,
            System.Globalization.CultureInfo? culture,
            object? value,
            Type destinationType) =>
            destinationType == typeof(string) && value is MaskRgba rgba
                ? $"{rgba.Red}, {rgba.Green}, {rgba.Blue}, {rgba.Alpha}"
                : base.ConvertTo(
                    context,
                    culture,
                    value,
                    destinationType);
    }

    /// <summary>GTS collision insets expand in CSS order: top, right, bottom, left.</summary>
    internal sealed class GtsCollisionAdjustConverter : ExpandableObjectConverter
    {
        private static readonly string[] Edges = ["Top", "Right", "Bottom", "Left"];

        public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

        public override PropertyDescriptorCollection GetProperties(
            ITypeDescriptorContext? context,
            object? value,
            Attribute[]? attributes)
        {
            var properties = TypeDescriptor.GetProperties(typeof(CollisionAdjust), attributes ?? []);

            return new PropertyDescriptorCollection(
                Edges.Select(edge =>
                    TypeDescriptor.CreateProperty(
                        typeof(CollisionAdjust),
                        properties[edge]!,
                        new DescriptionAttribute(
                            $"Collision inset on the {edge.ToLowerInvariant()} edge; positive shrinks, negative expands."),
                        NotifyParentPropertyAttribute.Yes)).ToArray(),
                true);
        }

        public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

        public override object CreateInstance(ITypeDescriptorContext? context, System.Collections.IDictionary values) =>
            new CollisionAdjust(
                (int)values["Top"]!,
                (int)values["Bottom"]!,
                (int)values["Left"]!,
                (int)values["Right"]!);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object? ConvertTo(
            ITypeDescriptorContext? context,
            System.Globalization.CultureInfo? culture,
            object? value,
            Type destinationType) =>
            destinationType == typeof(string) && value is CollisionAdjust insets
                ? $"{insets.Top}, {insets.Right}, {insets.Bottom}, {insets.Left}"
                : base.ConvertTo(
                    context,
                    culture,
                    value,
                    destinationType);
    }
}
