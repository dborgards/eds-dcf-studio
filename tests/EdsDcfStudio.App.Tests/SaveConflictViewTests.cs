using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Services;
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

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Escape, true, UnsavedAnswer.KeepOpen)]
    [InlineData(PhysicalKey.Enter, true, UnsavedAnswer.Save)]
    [InlineData(PhysicalKey.Enter, false, UnsavedAnswer.KeepOpen)]
    [InlineData(null, true, UnsavedAnswer.Discard)]
    public async Task The_question_before_closing_has_three_answers(PhysicalKey? key, bool canSave, UnsavedAnswer expected)
    {
        MainWindow? window = null;
        await using ServiceProvider services = App
            .ConfigureServices(Application.Current!, () => window, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        window = new MainWindow { DataContext = services.GetRequiredService<MainWindowViewModel>() };
        window.Show();

        Task<UnsavedAnswer> asked = services.GetRequiredService<IConfirmationService>().ConfirmCloseUnsavedAsync("valve.eds", canSave);
        Dispatcher.UIThread.RunJobs();
        ConfirmDialog dialog = window.OwnedWindows.Should().ContainSingle().Which.Should().BeOfType<ConfirmDialog>().Subject;
        dialog.FindControl<Button>("SaveButton")!.IsVisible.Should().Be(canSave);
        if (key is { } pressed)
        {
            dialog.KeyPressQwerty(pressed, RawInputModifiers.None);
        }
        else
        {
            dialog.FindControl<Button>("ConfirmButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        Dispatcher.UIThread.RunJobs();
        (await asked).Should().Be(expected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_device_description_dropped_on_the_window_opens()
    {
        string[] files = [.. new[] { "sample-device.eds", "sample-node.dcf" }.Select(n => Path.Join(AppContext.BaseDirectory, "TestData", n))];
        await using ServiceProvider services = App
            .ConfigureServices(Application.Current!, () => null, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        using var data = new DataTransfer();
        foreach (string path in (string[])[.. files, Path.Join(_directory, "notes.txt")])
        {
            data.Add(DataTransferItem.CreateFile(DroppedFile.At(path)));
        }

        var middle = new Point(620, 400);
        window.DragDrop(middle, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(middle, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        window.DragDrop(middle, RawDragEventType.Drop, data, DragDropEffects.Copy);
        for (int i = 0; i < 300 && viewModel.Documents.Count < files.Length; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        viewModel.Documents.Select(d => d.Title).Should().Equal("sample-device.eds", "sample-node.dcf");
        window.Close();
    }

    // The headless platform has no files of its own: one that says where it lies, which is all a drop asks for.
    public class DroppedFile : DispatchProxy
    {
        private Uri? _path;

        public static IStorageFile At(string path)
        {
            IStorageFile file = Create<IStorageFile, DroppedFile>();
            ((DroppedFile)(object)file)._path = new Uri(path);
            return file;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
        {
            "get_Path" => _path,
            "get_Name" => Path.GetFileName(_path!.LocalPath),
            _ => null,
        };
    }
}
