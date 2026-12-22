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

/// <summary>What the window does when the file to be saved was changed by another program.</summary>
public sealed class SaveConflictViewTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public SaveConflictViewTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [AvaloniaFact]
    public async Task A_save_says_that_the_file_was_changed_outside_and_offers_another_name()
    {
        string path = Path.Join(_directory, "sample-device.eds");
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"), path);
        MainWindow? window = null;
        await using ServiceProvider services = App
            .ConfigureServices(Application.Current!, () => window, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenFileAsync(path);
        viewModel.ActiveDocument!.GoTo(0x1017, null).Should().BeTrue();
        ObjectFieldViewModel field = viewModel.ActiveDocument.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "500";
        field.Commit().Should().BeTrue();
        await File.AppendAllTextAsync(path, "; other editor\n", TestContext.Current.CancellationToken);
        byte[] changed = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        // Not by the shortcut: on macOS the native menu owns it, which the headless platform does not have.
        viewModel.SaveCommand.Execute(null);
        for (int i = 0; i < 200 && window.OwnedWindows.Count == 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        ConfirmDialog dialog = window.OwnedWindows.Should().ContainSingle().Which.Should().BeOfType<ConfirmDialog>().Subject;
        dialog.Title.Should().Be("File changed outside the application");
        dialog.Message.Should().StartWith("sample-device.eds was changed outside the application");
        dialog.ConfirmText.Should().Be("Save As…");

        // Escape leaves everything as it is.
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        window.OwnedWindows.Should().BeEmpty();
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(changed);
        File.Exists(path + ".bak").Should().BeFalse();
        viewModel.ActiveDocument!.IsModified.Should().BeTrue();
        viewModel.StatusText.Should().Be("sample-device.eds was not saved: the file was changed outside the application.");
        window.Close();
    }
}
