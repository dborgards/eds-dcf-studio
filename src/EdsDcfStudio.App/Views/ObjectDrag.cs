using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// Lets the objects of a tree or table be dragged onto a PDO or SRDO. A drag starts only while
/// those are shown and one of them can take the object, so that nothing is dragged that has no place to go.
/// </summary>
internal static class ObjectDrag
{
    // How far the pointer moves with the button down before a press is a drag.
    private const double Threshold = 6;

    /// <summary>What a drag carries: the object itself, within this process.</summary>
    public static DataFormat<ObjectEntryViewModel> Format { get; }
        = DataFormat.CreateInProcessFormat<ObjectEntryViewModel>("eds-dcf-studio-object");

    // macOS offers a drag to a window only if it carries a type of its own, and an in-process format is
    // none: without a second format nothing takes the drop there. Text would do too, but every text
    // editor would take it.
    private static readonly DataFormat<string> _address = DataFormat.CreateStringApplicationFormat("eds-dcf-studio-object-address");

    /// <summary>The data of a drag of <paramref name="entry"/>.</summary>
    /// <param name="entry">The object or sub-object.</param>
    public static DataTransfer Data(ObjectEntryViewModel entry)
    {
        DataTransferItem item = DataTransferItem.Create(Format, entry);
        item.Set(_address, entry.FullAddress);
        DataTransfer data = new();
        data.Add(item);
        return data;
    }

    /// <summary>Whether the view that shows the PDOs or the SRDOs has a place for the object.</summary>
    internal static bool IsTaken(DocumentViewModel document, ObjectEntryViewModel entry)
        => (document.ShowPdos && document.Pdos!.Accepts(entry)) || (document.ShowSrdos && document.Srdos!.Accepts(entry));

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
            if (document() is { } shown && IsTaken(shown, start.Entry))
            {
                await DragDrop.DoDragDropAsync(start.Args, Data(start.Entry), DragDropEffects.Link);
            }
        }
    }
}
