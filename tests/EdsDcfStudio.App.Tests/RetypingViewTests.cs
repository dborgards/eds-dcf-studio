using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The object type and the data type in the details panel: pencil, list, choice and Escape.</summary>
public sealed class RetypingViewTests : IDisposable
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

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync(string file = "sample-device.eds", ushort index = 0x2000)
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

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static ChoiceFieldView Field(Window window, string name) => window.FindControl<ChoiceFieldView>(name)!;

    private static Button Pencil(ChoiceFieldView field) => field.FindControl<Button>("EditButton")!;

    private static ComboBox Box(ChoiceFieldView field) => field.FindControl<ComboBox>("ChoiceBox")!;

    private static ComboBox Begin(ChoiceFieldView field)
    {
        Pencil(field).Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return Box(field);
    }

    [AvaloniaFact]
    public async Task A_member_of_a_DEFSTRUCT_shows_its_data_type_and_takes_another()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        Field(window, "MemberTypeField").IsEffectivelyVisible.Should().BeFalse();
        document.BeginAddObject();
        (document.StructureForm!.IndexText, document.StructureForm.Name, document.StructureForm.SelectedObjectType) = ("60", "Sample", "DEFSTRUCT");
        document.StructureForm.SubmitCommand.Execute(null);
        document.Run(StructureAction.AddSubObject);
        document.StructureForm!.Name = "Time";
        document.StructureForm.SubmitCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        ChoiceFieldView field = Field(window, "MemberTypeField");
        field.IsEffectivelyVisible.Should().BeTrue();
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("UNSIGNED32");
        Begin(field).SelectedItem = "REAL32";
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.DefaultValue.Should().Be("0x0008");
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("REAL32");
    }

    [AvaloniaFact]
    public async Task The_pencil_opens_the_list_and_choosing_applies()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ChoiceFieldView field = Field(window, "DataTypeField");
        Pencil(field).IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Border>("DataTypeChip")!.IsEffectivelyVisible.Should().BeFalse();

        ComboBox box = Begin(field);

        box.IsEffectivelyVisible.Should().BeTrue();
        box.IsDropDownOpen.Should().BeTrue();
        box.SelectedItem.Should().Be("INTEGER16");
        document.History.CanUndo.Should().BeFalse("opening the list chooses nothing");

        box.SelectedItem = "UNSIGNED32";
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.DataType.Should().Be("UNSIGNED32");
        document.History.Position.Should().Be(1);
        box.IsDropDownOpen.Should().BeFalse();
        box.IsEffectivelyVisible.Should().BeFalse();
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("UNSIGNED32");
        Pencil(field).IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_click_on_an_entry_of_the_list_applies_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ComboBox box = Begin(Field(window, "ObjectTypeField"));
        Control item = box.ContainerFromIndex(2)!;
        TopLevel root = TopLevel.GetTopLevel(item)!;
        Point middle = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), root)!.Value;

        root.MouseDown(middle, MouseButton.Left);
        root.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.ObjectType.Should().Be("RECORD");
        document.History.Position.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task The_keyboard_opens_the_list_and_chooses_from_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ChoiceFieldView field = Field(window, "ObjectTypeField");
        Pencil(field).Focus();

        Press(window, Key.Enter, PhysicalKey.Enter);
        Box(field).IsDropDownOpen.Should().BeTrue();
        Press(window, Key.Down, PhysicalKey.ArrowDown);
        document.History.CanUndo.Should().BeFalse("moving through the list chooses nothing");
        Press(window, Key.Enter, PhysicalKey.Enter);

        document.SelectedEntry!.ObjectType.Should().Be("ARRAY");
        document.History.Position.Should().Be(1);
        Pencil(Field(window, "ObjectTypeField")).IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Escape_cancels()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ChoiceFieldView field = Field(window, "ObjectTypeField");
        ComboBox box = Begin(field);

        Press(window, Key.Escape, PhysicalKey.Escape);

        box.IsDropDownOpen.Should().BeFalse();
        box.IsEffectivelyVisible.Should().BeFalse();
        document.SelectedEntry!.ObjectTypeField.IsEditing.Should().BeFalse();
        document.History.CanUndo.Should().BeFalse();
        Pencil(field).IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_list_closed_without_a_choice_closes_the_editor()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ChoiceFieldView field = Field(window, "DataTypeField");
        ComboBox box = Begin(field);

        box.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.DataTypeField.IsEditing.Should().BeFalse();
        box.IsEffectivelyVisible.Should().BeFalse();
        document.History.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task An_XDD_offers_the_types_like_an_EDS()
    {
        (MainWindow window, _) = await OpenAsync("roundtrip/lf.xdd");

        window.FindControl<StackPanel>("TypeEditors")!.IsEffectivelyVisible.Should().BeTrue();
    }
}
