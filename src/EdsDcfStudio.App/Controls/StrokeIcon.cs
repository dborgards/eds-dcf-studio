using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// A line icon. The geometry is authored on a 24 × 24 grid and drawn as a round-capped stroke in
/// the inherited foreground colour, so an icon looks right in any button state and either theme
/// without a second set of resources.
/// </summary>
public sealed class StrokeIcon : Control
{
    private const double GridSize = 24;

    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<StrokeIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<StrokeIcon, double>(nameof(StrokeThickness), 2);

    static StrokeIcon()
    {
        AffectsRender<StrokeIcon>(DataProperty, StrokeThicknessProperty, TextElement.ForegroundProperty);
        // The text or the button beside it says what it means.
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<StrokeIcon>(AccessibilityView.Raw);
        WidthProperty.OverrideDefaultValue<StrokeIcon>(18);
        HeightProperty.OverrideDefaultValue<StrokeIcon>(18);
    }

    /// <summary>The icon's outline on the 24 × 24 grid.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Stroke width in grid units; 2 is the weight the icon set is drawn for.</summary>
    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } data)
        {
            return;
        }

        double scale = Math.Min(Bounds.Width, Bounds.Height) / GridSize;
        var pen = new Pen(TextElement.GetForeground(this), StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, data);
        }
    }
}
