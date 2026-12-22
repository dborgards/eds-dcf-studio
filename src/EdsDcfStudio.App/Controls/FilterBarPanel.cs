using Avalonia;
using Avalonia.Controls;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// A tool bar of three parts — toggles, a text box and a choice — on one row where they fit, with the text
/// box taking the room that is left. Where they do not, the text box and the choice go below the toggles, and
/// where even those two do not fit side by side, each gets a row. It measures its parts, so no language and
/// no font can make them overlap.
/// </summary>
public sealed class FilterBarPanel : Panel
{
    private const double Gap = 8;
    private const double RowGap = 6;

    /// <summary>The least width the text box is worth showing with.</summary>
    private const double TextMinWidth = 90;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 3)
        {
            return base.MeasureOverride(availableSize);
        }

        Children[0].Measure(availableSize);
        Children[2].Measure(availableSize);
        Rect[] places = Places(availableSize.Width);
        Children[1].Measure(new Size(places[1].Width, availableSize.Height));
        places = Places(availableSize.Width);
        return new Size(
            double.IsFinite(availableSize.Width) ? availableSize.Width : places.Max(p => p.Right),
            places.Max(p => p.Bottom));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 3)
        {
            return base.ArrangeOverride(finalSize);
        }

        Rect[] places = Places(finalSize.Width);
        for (int i = 0; i < places.Length; i++)
        {
            Children[i].Arrange(places[i]);
        }

        return finalSize;
    }

    private Rect[] Places(double width)
    {
        Size toggles = Children[0].DesiredSize;
        double textHeight = Children[1].DesiredSize.Height;
        Size choice = Children[2].DesiredSize;
        if (!double.IsFinite(width))
        {
            width = toggles.Width + TextMinWidth + choice.Width + (2 * Gap);
        }

        double choiceWidth = Math.Min(choice.Width, width);
        if (toggles.Width + TextMinWidth + choiceWidth + (2 * Gap) <= width)
        {
            double height = Math.Max(Math.Max(toggles.Height, textHeight), choice.Height);
            return
            [
                new Rect(0, 0, toggles.Width, height),
                new Rect(toggles.Width + Gap, 0, width - toggles.Width - choiceWidth - (2 * Gap), height),
                new Rect(width - choiceWidth, 0, choiceWidth, height),
            ];
        }

        double second = toggles.Height + RowGap;
        if (TextMinWidth + Gap + choiceWidth <= width)
        {
            double height = Math.Max(textHeight, choice.Height);
            return
            [
                new Rect(0, 0, Math.Min(toggles.Width, width), toggles.Height),
                new Rect(0, second, width - choiceWidth - Gap, height),
                new Rect(width - choiceWidth, second, choiceWidth, height),
            ];
        }

        return
        [
            new Rect(0, 0, Math.Min(toggles.Width, width), toggles.Height),
            new Rect(0, second, width, textHeight),
            new Rect(0, second + textHeight + RowGap, choiceWidth, choice.Height),
        ];
    }
}
