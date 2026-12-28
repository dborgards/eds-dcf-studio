using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Tests;

/// <summary>The dialogs for files of test cases, asked of a platform that answers by itself.</summary>
public sealed class FilePickerServiceTests
{
    [AvaloniaFact]
    public async Task Test_cases_are_opened_from_a_JSON_file()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        (await picker.PickPdoTestsAsync()).Should().BeNull("the dialog was cancelled");

        dialogs.Answer = Path.Join(Path.GetTempPath(), "drive.pdotests.json");
        (await picker.PickPdoTestsAsync()).Should().Be(dialogs.Answer);

        FilePickerOpenOptions options = dialogs.Asked.Should().BeOfType<FilePickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["Sim_TestsOpenTitle"]);
        options.AllowMultiple.Should().BeFalse();
        options.FileTypeFilter.Should().ContainSingle().Which.Patterns.Should().Equal("*.json");
    }

    [AvaloniaFact]
    public async Task The_place_for_test_cases_is_suggested_beside_the_device()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        string suggested = Path.Join(Path.GetTempPath(), "drive.pdotests.json");
        (await picker.PickPdoTestsLocationAsync(suggested)).Should().BeNull("the dialog was cancelled");

        dialogs.Answer = suggested;
        (await picker.PickPdoTestsLocationAsync(suggested)).Should().Be(suggested);

        FilePickerSaveOptions options = dialogs.Asked.Should().BeOfType<FilePickerSaveOptions>().Subject;
        options.Title.Should().Be(Localizer["Sim_TestsSaveTitle"]);
        options.SuggestedFileName.Should().Be("drive.pdotests.json");
        Path.TrimEndingDirectorySeparator(options.SuggestedStartLocation!.TryGetLocalPath()!).Should().Be(Path.GetDirectoryName(suggested));
        options.ShowOverwritePrompt.Should().BeFalse("the test case is added to a file that is there");

        // A document that was never saved has no folder.
        foreach (string name in new[] { "new.pdotests.json", string.Empty })
        {
            await picker.PickPdoTestsLocationAsync(name);
            dialogs.Asked.Should().BeOfType<FilePickerSaveOptions>().Which.SuggestedStartLocation.Should().BeNull();
        }
    }

    [AvaloniaFact]
    public async Task A_folder_to_allow_is_asked_for_where_the_document_lies()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        string folder = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        (await picker.PickFolderToAllowAsync(folder)).Should().BeNull("the dialog was cancelled");
        dialogs.Answer = folder;
        Path.TrimEndingDirectorySeparator((await picker.PickFolderToAllowAsync(folder))!).Should().Be(folder);

        FolderPickerOpenOptions options = dialogs.Asked.Should().BeOfType<FolderPickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["Folder_AllowTitle"]);
        Path.TrimEndingDirectorySeparator(options.SuggestedStartLocation!.TryGetLocalPath()!).Should().Be(folder);

        Path.TrimEndingDirectorySeparator((await picker.PickFolderAsync())!).Should().Be(folder);
        options = dialogs.Asked.Should().BeOfType<FolderPickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["Folder_PickerTitle"]);
        options.SuggestedStartLocation.Should().BeNull();
    }

    [AvaloniaFact]
    public async Task Without_a_window_nothing_is_asked()
    {
        FilePickerService picker = new(() => null, Localizer);

        (await picker.PickFolderAsync()).Should().BeNull();
        (await picker.PickPdoTestsAsync()).Should().BeNull();
        (await picker.PickPdoTestsLocationAsync("new.pdotests.json")).Should().BeNull();
    }

    private static ILocalizer Localizer { get; } = new Localizer(CultureInfo.InvariantCulture);

    private static (FilePickerService Picker, Dialogs Dialogs) Create()
    {
        IStorageProvider provider = DispatchProxy.Create<IStorageProvider, Dialogs>();
        Window window = new();

        // The headless platform has no dialogs, and a window takes no other provider.
        typeof(TopLevel).GetField("_storageProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, provider);
        return (new FilePickerService(() => window, Localizer), (Dialogs)provider);
    }

    // Avalonia's storage interfaces are not to be implemented by applications, hence the proxies.
    internal class Dialogs : DispatchProxy
    {
        public string? Answer { get; set; }

        public object? Asked { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case nameof(IStorageProvider.OpenFilePickerAsync):
                    Asked = args![0];
                    return Task.FromResult<IReadOnlyList<IStorageFile>>(Answer is null ? [] : [Item<IStorageFile>(Answer)]);
                case nameof(IStorageProvider.OpenFolderPickerAsync):
                    Asked = args![0];
                    return Task.FromResult<IReadOnlyList<IStorageFolder>>(Answer is null ? [] : [Item<IStorageFolder>(Answer)]);
                case nameof(IStorageProvider.SaveFilePickerAsync):
                    Asked = args![0];
                    return Task.FromResult(Answer is null ? null : Item<IStorageFile>(Answer));
                case nameof(IStorageProvider.TryGetFolderFromPathAsync):
                    return Task.FromResult<IStorageFolder?>(Item<IStorageFolder>(((Uri)args![0]!).LocalPath));
                default:
                    throw new NotSupportedException(targetMethod.Name);
            }
        }

        private static T Item<T>(string path)
            where T : class, IStorageItem
        {
            T item = Create<T, StorageItem>();
            ((StorageItem)(object)item).Location = new Uri(path);
            return item;
        }
    }

    internal class StorageItem : DispatchProxy
    {
        public Uri? Location { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => targetMethod!.Name == "get_Path" ? Location : throw new NotSupportedException(targetMethod.Name);
    }
}
