using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The "Insert objects" page and the ways to it.</summary>
public sealed class InsertObjectsViewTests : IDisposable
{
    private readonly string _settingsDirectory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose() => Directory.Delete(_settingsDirectory, recursive: true);

    [AvaloniaFact]
    public async Task The_form_of_a_new_object_leads_to_the_page_and_ticked_objects_are_inserted()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"));
        viewModel.AddObjectCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        InsertObjectsView page = window.FindControl<InsertObjectsView>("InsertPanel")!;
        page.IsVisible.Should().BeFalse();

        Button way = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InsertObjectsButton" && b.IsEffectivelyVisible);
        way.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeTrue();
        ComboBox source = page.FindControl<ComboBox>("SourceBox")!;
        source.SelectedItem = viewModel.InsertForm!.Sources.Single(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));
        Dispatcher.UIThread.RunJobs();
        Button insert = page.FindControl<Button>("InsertButton")!;
        insert.IsEffectivelyEnabled.Should().BeFalse();
        CheckBox free = page.GetVisualDescendants().OfType<CheckBox>().First(c => c.IsEffectivelyEnabled);
        free.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        insert.IsEffectivelyEnabled.Should().BeTrue();
        insert.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeFalse();
        viewModel.ActiveDocument!.ObjectCount.Should().Be(8);
        window.Close();
    }
}
