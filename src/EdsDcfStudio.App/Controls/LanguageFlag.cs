using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// The flag shown beside a language in the language menu; a globe for "follow the system".
/// </summary>
/// <remarks>
/// Drawn in code rather than taken from an emoji font or image files: flag emoji do not render on
/// Windows, and eight small drawings do not justify an asset pipeline. The drawings are
/// simplified for a 21 × 14 pixel size. A flag stands for a language here, not for a country —
/// which is why the language's own name is always shown next to it.
/// </remarks>
public sealed class LanguageFlag : Control
{
    private const double W = 24;
    private const double H = 16;

    public static readonly StyledProperty<string?> LanguageProperty =
        AvaloniaProperty.Register<LanguageFlag, string?>(nameof(Language));

    private static readonly IBrush Outline = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));

    static LanguageFlag()
    {
        AffectsRender<LanguageFlag>(LanguageProperty, TextElement.ForegroundProperty);
        WidthProperty.OverrideDefaultValue<LanguageFlag>(21);
        HeightProperty.OverrideDefaultValue<LanguageFlag>(14);
    }

    /// <summary>The language tag (<c>de</c>, <c>zh-Hans</c>, …), or <see langword="null"/> for the system entry.</summary>
    public string? Language
    {
        get => GetValue(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double scale = Math.Min(Bounds.Width / W, Bounds.Height / H);

        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (Language is not { } language)
            {
                DrawGlobe(context);
                return;
            }

            var frame = new RoundedRect(new Rect(0, 0, W, H), 2.5);
            using (context.PushClip(frame))
            {
                switch (language)
                {
                    case "en": DrawUnitedKingdom(context); break;
                    case "de": DrawHorizontalBands(context, (1, "#000000"), (1, "#DD0000"), (1, "#FFCE00")); break;
                    case "fr": DrawVerticalBands(context, "#0055A4", "#FFFFFF", "#EF4135"); break;
                    case "it": DrawVerticalBands(context, "#009246", "#FFFFFF", "#CE2B37"); break;
                    case "es": DrawHorizontalBands(context, (1, "#AA151B"), (2, "#F1BF00"), (1, "#AA151B")); break;
                    case "zh-Hans": DrawChina(context); break;
                    case "ko": DrawKorea(context); break;
                    case "ja": DrawJapan(context); break;
                    default: context.FillRectangle(Outline, new Rect(0, 0, W, H)); break;
                }
            }

            // A hairline keeps flags with white areas visible on a white surface.
            context.DrawRectangle(null, new Pen(Outline, 0.8), frame);
        }
    }

    private void DrawGlobe(DrawingContext context)
    {
        var pen = new Pen(TextElement.GetForeground(this), 1.5, lineCap: PenLineCap.Round);
        var center = new Point(W / 2, H / 2);
        context.DrawEllipse(null, pen, center, 7, 7);
        context.DrawEllipse(null, pen, center, 3, 7);
        context.DrawLine(pen, new Point(center.X - 7, center.Y), new Point(center.X + 7, center.Y));
    }

    private static void DrawHorizontalBands(DrawingContext context, params (double Weight, string Color)[] bands)
    {
        double total = bands.Sum(b => b.Weight);
        double y = 0;
        foreach ((double weight, string color) in bands)
        {
            double height = H * weight / total;
            context.FillRectangle(Brush.Parse(color), new Rect(0, y, W, height + 0.2));
            y += height;
        }
    }

    private static void DrawVerticalBands(DrawingContext context, params string[] colors)
    {
        double width = W / colors.Length;
        for (int i = 0; i < colors.Length; i++)
        {
            context.FillRectangle(Brush.Parse(colors[i]), new Rect(i * width, 0, width + 0.2, H));
        }
    }

    private static void DrawJapan(DrawingContext context)
    {
        context.FillRectangle(Brushes.White, new Rect(0, 0, W, H));
        context.DrawEllipse(Brush.Parse("#BC002D"), null, new Point(W / 2, H / 2), H * 0.3, H * 0.3);
    }

    private static void DrawChina(DrawingContext context)
    {
        IBrush yellow = Brush.Parse("#FFDE00");
        context.FillRectangle(Brush.Parse("#DE2910"), new Rect(0, 0, W, H));
        context.DrawGeometry(yellow, null, Star(new Point(4.2, 4.2), 2.6));
        Point[] smallStars = [new(8.4, 1.6), new(10, 3.3), new(10, 5.6), new(8.4, 7.2)];
        foreach (Point p in smallStars)
        {
            context.DrawGeometry(yellow, null, Star(p, 0.9));
        }
    }

    private static void DrawKorea(DrawingContext context)
    {
        IBrush red = Brush.Parse("#CD2E3A");
        IBrush blue = Brush.Parse("#0047A0");
        var center = new Point(W / 2, H / 2);
        const double r = 4;

        context.FillRectangle(Brushes.White, new Rect(0, 0, W, H));

        // Taegeuk: red above, blue below, divided by an S-curve and tilted.
        using (context.PushTransform(Rotation(33.7, center)))
        {
            context.DrawEllipse(blue, null, center, r, r);

            var upper = new StreamGeometry();
            using (StreamGeometryContext g = upper.Open())
            {
                g.BeginFigure(new Point(center.X - r, center.Y), isFilled: true);
                g.ArcTo(new Point(center.X + r, center.Y), new Size(r, r), 0, false, SweepDirection.Clockwise);
                g.EndFigure(true);
            }

            context.DrawGeometry(red, null, upper);
            context.DrawEllipse(red, null, new Point(center.X - r / 2, center.Y), r / 2, r / 2);
            context.DrawEllipse(blue, null, new Point(center.X + r / 2, center.Y), r / 2, r / 2);
        }

        // The four trigrams, three bars each; a bar is solid or broken in the middle.
        DrawTrigram(context, new Point(5.0, 3.4), -56.3, solid: [true, true, true]);
        DrawTrigram(context, new Point(19.0, 3.4), 56.3, solid: [false, true, false]);
        DrawTrigram(context, new Point(5.0, 12.6), 56.3, solid: [true, false, true]);
        DrawTrigram(context, new Point(19.0, 12.6), -56.3, solid: [false, false, false]);
    }

    private static void DrawTrigram(DrawingContext context, Point center, double angle, bool[] solid)
    {
        var pen = new Pen(Brushes.Black, 0.75);
        using (context.PushTransform(Rotation(angle, center)))
        {
            for (int i = 0; i < solid.Length; i++)
            {
                double y = center.Y + ((i - 1) * 1.15);
                if (solid[i])
                {
                    context.DrawLine(pen, new Point(center.X - 2, y), new Point(center.X + 2, y));
                }
                else
                {
                    context.DrawLine(pen, new Point(center.X - 2, y), new Point(center.X - 0.3, y));
                    context.DrawLine(pen, new Point(center.X + 0.3, y), new Point(center.X + 2, y));
                }
            }
        }
    }

    private static void DrawUnitedKingdom(DrawingContext context)
    {
        IBrush red = Brush.Parse("#C8102E");
        context.FillRectangle(Brush.Parse("#012169"), new Rect(0, 0, W, H));

        var whiteDiagonal = new Pen(Brushes.White, H / 5);
        var redDiagonal = new Pen(red, H / 15);
        context.DrawLine(whiteDiagonal, new Point(0, 0), new Point(W, H));
        context.DrawLine(whiteDiagonal, new Point(0, H), new Point(W, 0));
        context.DrawLine(redDiagonal, new Point(0, 0), new Point(W, H));
        context.DrawLine(redDiagonal, new Point(0, H), new Point(W, 0));

        context.FillRectangle(Brushes.White, new Rect((W / 2) - (H / 6), 0, H / 3, H));
        context.FillRectangle(Brushes.White, new Rect(0, H / 3, W, H / 3));
        context.FillRectangle(red, new Rect((W / 2) - (H / 10), 0, H / 5, H));
        context.FillRectangle(red, new Rect(0, H * 0.4, W, H / 5));
    }

    private static Matrix Rotation(double degrees, Point center)
        => Matrix.CreateTranslation(-center.X, -center.Y)
            * Matrix.CreateRotation(Math.PI * degrees / 180)
            * Matrix.CreateTranslation(center.X, center.Y);

    private static StreamGeometry Star(Point center, double radius)
    {
        var star = new StreamGeometry();
        using StreamGeometryContext g = star.Open();
        for (int i = 0; i < 10; i++)
        {
            double r = i % 2 == 0 ? radius : radius * 0.382;
            double angle = (-Math.PI / 2) + (i * Math.PI / 5);
            var point = new Point(center.X + (r * Math.Cos(angle)), center.Y + (r * Math.Sin(angle)));
            if (i == 0)
            {
                g.BeginFigure(point, isFilled: true);
            }
            else
            {
                g.LineTo(point);
            }
        }

        g.EndFigure(true);
        return star;
    }
}
