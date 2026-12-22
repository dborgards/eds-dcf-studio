using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// Lets the objects of a tree or table be dragged onto a PDO. A drag starts only while the PDOs are
/// shown and one of them can take the object, so that nothing is dragged that has no place to go.
/// </summary>
internal static class ObjectDrag
{
    // How far the pointer moves with the button down before a press is a drag.
    private const double Threshold = 6;

    /// <summary>What a drag carries: the object itself, within this process.</summary>
    public static DataFormat<ObjectEntryViewModel> Format { get; }
        = DataFormat.CreateInProcessFormat<ObjectEntryViewModel>("eds-dcf-studio-object");

    /// <summary>Makes the objects shown in <paramref name="source"/> draggable.</summary>
    /// <param name="source">The tree or the table.</param>
    /// <param name="document">The document in front.</param>
    public static void Attach(Control source, Func<DocumentViewModel?> document)
    {
        (PointerPressedEventArgs Args, Point At, ObjectEntryViewModel Entry)? pressed = null;

        // The rows handle the press to select, which must not keep it from being the start of a drag.
        source.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        source.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        source.AddHandler(InputElement.PointerReleasedEvent, (_, _) => pressed = null, RoutingStrategies.Bubble, handledEventsToo: true);
        source.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => pressed = null, RoutingStrategies.Bubble, handledEventsToo: true);

        void OnPressed(object? sender, PointerPressedEventArgs e)
            => pressed = e.GetCurrentPoint(source).Properties.IsLeftButtonPressed
                && (e.Source as Visual)?.FindAncestorOfType<StyledElement>(includeSelf: true)?.DataContext is ObjectEntryViewModel entry
                    ? (e, e.GetPosition(source), entry)
                    : null;

        async void OnMoved(object? sender, PointerEventArgs e)
        {
            if (pressed is not { } start)
            {
                return;
            }

            Point moved = e.GetPosition(source) - start.At;
            if (Math.Abs(moved.X) < Threshold && Math.Abs(moved.Y) < Threshold)
            {
                return;
            }

            pressed = null;
            if (document() is { ShowPdos: true, Pdos: { } pdos } && pdos.Accepts(start.Entry))
            {
                DataTransfer data = new();
                data.Add(DataTransferItem.Create(Format, start.Entry));
                await DragDrop.DoDragDropAsync(start.Args, data, DragDropEffects.Link);
            }
        }
    }
}
