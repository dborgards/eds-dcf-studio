using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The check boxes of <c>ObjFlags</c> and the text fields of a DCF in the details panel and on the card of several rows.</summary>
public sealed class AttributeViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync(string file, ushort index)
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        viewModel.ActiveDocument!.GoTo(index, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument);
    }

    private static void Click(Window window, Control control)
    {
        Point at = control.TranslatePoint(new Point(10, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static bool Shown(Window window, string name) => window.FindControl<Control>(name)!.IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task A_click_on_a_flag_box_changes_the_object_and_undo_clears_the_box()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("sample-node.dcf", 0x2000);
        CheckBox write = window.FindControl<CheckBox>("RefuseWriteChoice")!;
        write.IsEffectivelyVisible.Should().BeTrue();
        write.IsChecked.Should().BeFalse();
        Shown(window, "OtherObjFlags").Should().BeFalse();

        write.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Click(window, write);

        document.SelectedEntry!.ObjFlags.Should().Be(1);
        write.IsChecked.Should().BeTrue();
        window.FindControl<CheckBox>("RefuseReadChoice")!.IsChecked.Should().BeFalse();

        document.Undo();
        Dispatcher.UIThread.RunJobs();

        write.IsChecked.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_DCF_shows_the_denotation_field_and_takes_text()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("sample-node.dcf", 0x2000);
        FieldView field = window.FindControl<FieldView>("DenotationField")!;
        field.IsEffectivelyVisible.Should().BeTrue();

        document.SelectedEntry!.DenotationField.BeginEdit();
        Dispatcher.UIThread.RunJobs();
        TextBox box = field.FindControl<TextBox>("EditBox")!;
        box.Text = "Inlet valve";
        box.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("Inlet valve");
    }

    [AvaloniaFact]
    public async Task A_DOMAIN_object_of_a_DCF_shows_its_files()
    {
        (MainWindow window, _) = await OpenAsync("convert-node.dcf", 0x1F50);

        Shown(window, "UploadFileField").Should().BeTrue();
        window.FindControl<FieldView>("DownloadFileField")!.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("down.bin");
    }

    [AvaloniaFact]
    public async Task An_EDS_has_the_flag_boxes_but_no_denotation()
    {
        (MainWindow window, _) = await OpenAsync("sample-device.eds", 0x2000);

        Shown(window, "ObjFlagEditors").Should().BeTrue();
        Shown(window, "DenotationField").Should().BeFalse();
        Shown(window, "UploadFileField").Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task An_opened_XDD_shows_the_flag_boxes()
    {
        (MainWindow window, _) = await OpenAsync("roundtrip/crlf.xdd", 0x2000);

        Shown(window, "ObjFlagEditors").Should().BeTrue();
        Shown(window, "DenotationField").Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_card_of_several_rows_shows_a_mixed_flag_and_sets_it_for_all()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("sample-node.dcf", 0x2000);
        document.IsTableView = true;
        ObjectEntryViewModel[] rows = [.. document.Rows.Where(r => r.FullAddress is "0x1017" or "0x2000")];
        rows[0].RefusesReadOnScan = true;
        document.SelectRows(rows);
        Dispatcher.UIThread.RunJobs();
        CheckBox read = window.FindControl<CheckBox>("SelectionRefuseReadChoice")!;
        read.IsEffectivelyVisible.Should().BeTrue();
        read.IsChecked.Should().BeNull();

        Click(window, read);

        read.IsChecked.Should().BeTrue();
        rows.Should().OnlyContain(r => r.RefusesReadOnScan);
    }
}
