using System.ComponentModel;
using System.Globalization;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Adds the selected GANI frame's editable timing to its read-only GTS source metadata.</summary>
internal sealed class AnimationFramePropertyAdapter : SourceFramePropertyAdapter
{
    private readonly AnimationDocument _document;
    private readonly AnimationDefinition _owner;
    private readonly AnimationFrameDefinition _frame;

    internal AnimationFramePropertyAdapter(AnimationDocument document, AnimationFrameDefinition frame,
        TilesheetDefinition sheet, TilesheetRegionDefinition region, int x, int y)
        : base(sheet, region, x, y)
    {
        _document = document;
        _owner = document.Definition;
        _frame = frame;
    }

    internal bool IsCurrent => ReferenceEquals(_document.Definition, _owner) && _owner.Frames.Contains(_frame);

    [Category("Selected frame")]
    [DisplayName("DurationSeconds")]
    [TypeConverter(typeof(OptionalFrameSecondsConverter))]
    [Description("Duration of this animation frame in seconds. Leave blank (null) to use Throttle time. A non-null duration must be positive.")]
    public double? DurationSeconds
    {
        get => _frame.DurationSeconds;
        set
        {
            if (!IsCurrent)
                throw new InvalidOperationException("This frame no longer belongs to the selected animation.");

            if (value is { } seconds && (!double.IsFinite(seconds) || seconds <= 0))
                throw new ArgumentOutOfRangeException(nameof(value), "Frame duration must be a finite, positive number or null.");

            _document.Edit(_frame, "Change frame duration", () => _frame.DurationSeconds = value);
        }
    }
}

/// <summary>Frame timing and source metadata for a previewed cycle owned by another definition.</summary>
internal sealed class ReadOnlyAnimationFramePropertyAdapter(AnimationFrameDefinition frame,
    TilesheetDefinition sheet, TilesheetRegionDefinition region) : SourceFramePropertyAdapter(sheet, region, frame.XTile, frame.YTile)
{
    [Category("Selected frame")]
    [Description("Duration of this animation frame in seconds. A blank value uses the cycle’s throttle time.")]
    public double? DurationSeconds => frame.DurationSeconds;
}

/// <summary>Accepts positive decimal seconds or blank/null for the frame-specific override.</summary>
internal sealed class OptionalFrameSecondsConverter : NullableConverter
{
    public OptionalFrameSecondsConverter() : base(typeof(double?)) { }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is null)
            return null;

        if (value is string text)
            return string.IsNullOrWhiteSpace(text) ? null :
                NonNegativeSecondsConverter.ParseSeconds(text, culture, allowZero: false);

        return base.ConvertFrom(context, culture, value);
    }
}
