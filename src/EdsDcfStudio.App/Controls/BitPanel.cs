using Avalonia;
using Avalonia.Controls;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// Places its children by the bits they take: the width stands for <see cref="TotalBits"/>, and a
/// child gets the part from its start bit over its length. The edges fall on whole pixels, so that
/// neighbours touch and the same bit is at the same place in every row.
/// </summary>
public sealed class BitPanel : Panel
{
    public static readonly StyledProperty<int> TotalBitsProperty = AvaloniaProperty.Register<BitPanel, int>(nameof(TotalBits), 64);

    public static readonly AttachedProperty<int> StartBitProperty = AvaloniaProperty.RegisterAttached<BitPanel, Control, int>("StartBit");

    public static readonly AttachedProperty<int> BitLengthProperty = AvaloniaProperty.RegisterAttached<BitPanel, Control, int>("BitLength");

    static BitPanel()
    {
        AffectsMeasure<BitPanel>(TotalBitsProperty);
        AffectsParentMeasure<BitPanel>(StartBitProperty, BitLengthProperty);
    }

    /// <summary>How many bits the whole width stands for.</summary>
    public int TotalBits
    {
        get => GetValue(TotalBitsProperty);
        set => SetValue(TotalBitsProperty, value);
    }

    public static int GetStartBit(Control control) => control.GetValue(StartBitProperty);

    public static void SetStartBit(Control control, int value) => control.SetValue(StartBitProperty, value);

    public static int GetBitLength(Control control) => control.GetValue(BitLengthProperty);

    public static void SetBitLength(Control control, int value) => control.SetValue(BitLengthProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        double height = 0;
        foreach (Control child in Children)
        {
            (double left, double right) = Edges(child, width);
            child.Measure(new Size(right - left, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(0, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (Control child in Children)
        {
            (double left, double right) = Edges(child, finalSize.Width);
            child.Arrange(new Rect(left, 0, right - left, finalSize.Height));
        }

        return finalSize;
    }

    private (double Left, double Right) Edges(Control child, double width)
    {
        double bit = width / Math.Max(1, TotalBits);
        int start = GetStartBit(child);
        double left = Math.Round(start * bit);
        return (left, Math.Max(left, Math.Round((start + GetBitLength(child)) * bit)));
    }
}
