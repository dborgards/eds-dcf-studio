using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>What the Mac App Store variant offers beyond the others, and the system calls behind it.</summary>
public sealed class SandboxViewTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose()
    {
        FileGrants.Current = null;
        Directory.Delete(_folder, recursive: true);
    }

    [AvaloniaFact]
    public void The_File_menu_asks_for_a_folder_in_a_sandbox_only()
    {
        HasEntry().Should().BeFalse();
        FileGrants.Current = new FileGrants(Path.Join(_folder, "own"), new Closed());
        HasEntry().Should().BeTrue();

        bool HasEntry()
        {
            (MainWindowViewModel viewModel, ILocalizer localizer) = Create(new PathPicker());
            return new MainMenu(viewModel, localizer, KeyModifiers.Meta).Menu.Items.OfType<NativeMenuItem>()
                .SelectMany(i => i.Menu!.Items.OfType<NativeMenuItem>()).Any(i => ReferenceEquals(i.Command, viewModel.AllowFolderCommand));
        }
    }

    [AvaloniaFact]
    public async Task The_data_sheet_flyout_offers_the_folder_when_the_EDS_is_not_found()
    {
        FileGrants.Current = new FileGrants(Path.Join(_folder, "own"), new Closed());
        string node = Path.Join(_folder, "node.dcf");
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"), node);
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create(new PathPicker { Path = _folder });
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenFileAsync(node);
        Dispatcher.UIThread.RunJobs();

        Button chip = window.FindControl<Button>("DataSheetChipButton")!;
        chip.Flyout!.ShowAt(chip);
        Dispatcher.UIThread.RunJobs();
        Button allow = ((Control)((Flyout)chip.Flyout).Content!).GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AllowDataSheetFolderButton");
        allow.IsVisible.Should().BeTrue();
        allow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        chip.Flyout.IsOpen.Should().BeFalse();
        viewModel.StatusText.Should().Be(localizer.Format("Status_FolderAllowed", Path.GetFileName(_folder)));
        window.Close();
    }

    // Outside a sandbox the system still answers these calls, so that their signatures are tried on every
    // pull request; eng/macos/check-store.sh tries the access itself.
    [Fact]
    public void The_system_calls_work_on_a_Mac()
    {
        MacSecurityScope.IsSandboxed.Should().BeFalse();
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var scope = new MacSecurityScope();
        string file = Path.Join(_folder, "ä 1.eds");
        File.WriteAllText(file, "[FileInfo]");

        string replacement = scope.CreateReplacementFolder(file)!;
        Directory.Exists(replacement).Should().BeTrue();
        Directory.Delete(replacement, recursive: true);

        scope.CanList(_folder).Should().BeTrue();
        scope.CanList(Path.Join(_folder, "missing")).Should().BeFalse();
        scope.CreateBookmark(Path.Join(_folder, "missing.eds")).Should().BeNull();
        scope.Open([1, 2, 3]).Should().BeFalse();
    }

    private (MainWindowViewModel ViewModel, ILocalizer Localizer) Create(IFilePickerService picker)
    {
        ServiceProvider services = App.ConfigureServices(Avalonia.Application.Current!, () => null, Path.Join(_folder, "settings.json"))
            .AddSingleton(picker)
            .BuildServiceProvider();
        return (services.GetRequiredService<MainWindowViewModel>(), services.GetRequiredService<ILocalizer>());
    }

    private sealed class Closed : ISecurityScope
    {
        public byte[]? CreateBookmark(string path) => null;

        public bool Open(byte[] bookmark) => false;

        public bool CanList(string folder) => false;

        public string? CreateReplacementFolder(string targetPath) => null;
    }
}
