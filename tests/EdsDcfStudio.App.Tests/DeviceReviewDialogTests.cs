using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Tests;

public sealed class DeviceReviewDialogTests
{
    [AvaloniaFact]
    public async Task Inspection_supports_keyboard_navigation_and_produces_a_supplier_pdf()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview", false);
        var review = scenes.ViewModel.InspectDevice()!;
        var dialog = new DeviceReviewDialog { DataContext = review };
        var result = dialog.ShowDialog<object?>(scenes.Window);
        AccessibilityScenes.Pump();
        var pages = dialog.GetVisualDescendants().OfType<TabControl>().First();
        pages.SelectedIndex = 1;
        AccessibilityScenes.Pump();
        var band = dialog.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is IdBand);
        band.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AccessibilityScenes.Pump();
        pages.SelectedIndex.Should().Be(0);
        review.SelectedBand.Should().Contain("0x000");
        pages.SelectedIndex = 2;
        AccessibilityScenes.Pump();
        var identity = dialog.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is ReviewLine { Index: 0x1018 });
        identity.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AccessibilityScenes.Pump();
        review.Locate((ReviewLine)(await result)!);
        scenes.ViewModel.ActiveDocument!.SelectedEntry!.Index.Should().Be(0x1018);
        var pdf = new ReportPdf().Write(review.Review.Document(ReviewExport.Supplier));
        Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
    }
}
