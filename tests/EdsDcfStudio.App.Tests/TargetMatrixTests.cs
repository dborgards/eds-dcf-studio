using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Tests;

public sealed class TargetMatrixTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    public void Dispose() => _folder.Delete(true);

    [AvaloniaTheory]
    [InlineData("de", false)]
    [InlineData("ja", true)]
    public async Task Selecting_a_cell_explains_the_risk_and_locates_the_actual_object(string language, bool dark)
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview", dark);
        var vm = scenes.ViewModel;
        await vm.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "safety-encoder.eds"));
        vm.Settings.SelectedLanguage = vm.Settings.Languages.Single(l => l.Tag == language);
        var doc = vm.ActiveDocument!;
        doc.ShowTargetCheck = true;
        AccessibilityScenes.Pump();
        var matrix = vm.CreateTargetMatrix()!;
        var dialog = new TargetMatrixDialog { DataContext = matrix };
        var result = dialog.ShowDialog<MatrixIssue?>(scenes.Window);
        AccessibilityScenes.Pump();
        var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is MatrixCell).ToList();
        buttons.Should().HaveCount(126);
        var button = buttons.Single(b => b.DataContext is MatrixCell { Row.Target.Key: "lely", Result.Feature: "SRDO" });
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AccessibilityScenes.Pump();
        matrix.Current!.IsRisk.Should().BeTrue();
        matrix.Evidence.Should().Contain("srdo.eds");
        matrix.Issues.First().Text.Should().Contain("TC105");
        var link = dialog.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is MatrixIssue { CanLocate: true });
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AccessibilityScenes.Pump();
        matrix.Locate((await result)!);
        doc.SelectedImportTarget!.Key.Should().Be("lely");
        doc.SelectedEntry!.FullAddress.Should().Be("0x6120");
        doc.TargetFindingHeader.Should().Contain("TC105");
        doc.HasUnsavedChanges.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Exports_guard_open_documents_and_leave_the_previous_report_on_failure()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview");
        var matrix = scenes.ViewModel.CreateTargetMatrix()!;
        var picker = scenes.Picker;
        var token = TestContext.Current.CancellationToken;
        string output = Path.Join(_folder.FullName, "report");
        picker.Path = null;
        await matrix.ExportAsync(picker, TargetPdf.Write);
        matrix.Status.Should().BeEmpty();
        picker.Path = scenes.ViewModel.ActiveDocument!.Document.FilePath!;
        await matrix.ExportAsync(picker, TargetPdf.Write);
        matrix.Status.Should().Contain(Path.GetFileName(picker.Path)!);
        picker.Path = output + ".csv";
        await matrix.ExportAsync(picker, TargetPdf.Write);
        File.Exists(picker.Path).Should().BeFalse();
        matrix.Status.Should().Contain("PDF");
        picker.Path = output + ".html";
        await matrix.ExportAsync(picker, TargetPdf.Write);
        (await File.ReadAllTextAsync(picker.Path, token)).Should().Contain(matrix.Snapshot.Sha256!);
        picker.Path = output + ".md";
        await matrix.ExportAsync(picker, TargetPdf.Write);
        (await File.ReadAllTextAsync(picker.Path, token)).Should().StartWith("# Target compatibility").And.Contain(matrix.Snapshot.Sha256!);
        picker.Path = output + ".json";
        await matrix.ExportAsync(picker, TargetPdf.Write);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(picker.Path, token));
        json.RootElement.GetProperty("sha256").GetString().Should().Be(matrix.Snapshot.Sha256);
        picker.Path = output + ".PDF";
        await matrix.ExportAsync(picker, TargetPdf.Write);
        var bytes = await File.ReadAllBytesAsync(picker.Path, token);
        Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(bytes[^32..]).Should().Contain("%%EOF");
        matrix.Status.Should().Contain("report.PDF");
        await matrix.ExportAsync(picker, _ => throw new IOException("render failed"));
        matrix.Status.Should().Contain("render failed");
        (await File.ReadAllBytesAsync(picker.Path, token)).Should().Equal(bytes);
    }
}
