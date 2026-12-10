using System.ComponentModel;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Expandable frame metadata copied into read-only child descriptors.</summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
internal sealed class SourceFramePropertyValue(
    string summary,
    params (string Name, object Value, string Description)[] values) : CustomTypeDescriptor
{
    private readonly PropertyDescriptorCollection _properties = new(
        values.Select(value => (PropertyDescriptor)new MetadataField(value.Name, value.Value, value.Description)).ToArray(),
        readOnly: true);

    public override TypeConverter GetConverter() => new ExpandableObjectConverter();
    public override PropertyDescriptorCollection GetProperties() => _properties;
    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => _properties;
    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
    public override string ToString() => summary;

    private sealed class MetadataField(string name, object value, string description)
        : PropertyDescriptor(name, [ReadOnlyAttribute.Yes, new DescriptionAttribute(description)])
    {
        public override Type ComponentType => typeof(SourceFramePropertyValue);
        public override Type PropertyType => value.GetType();
        public override bool IsReadOnly => true;
        public override object GetValue(object? component) => value;
        public override void SetValue(object? component, object? value) { }
        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override bool ShouldSerializeValue(object component) => false;
    }
}
