using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Tests;

/// <summary>The dialogs for configurations and files with migration rules, asked of a platform that answers by itself.</summary>
public sealed class MigrationRulesPickerTests
{
    [AvaloniaFact]
    public async Task Rules_are_opened_from_a_JSON_file()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        (await picker.PickMigrationRulesAsync()).Should().BeNull("the dialog was cancelled");

        dialogs.Answer = Path.Join(Path.GetTempPath(), "valve.migration.json");
        (await picker.PickMigrationRulesAsync()).Should().Be(dialogs.Answer);

        FilePickerOpenOptions options = dialogs.Asked.Should().BeOfType<FilePickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["Migrate_ChooseRules"]);
        options.AllowMultiple.Should().BeFalse();
        options.FileTypeFilter.Should().HaveCount(2).And.Subject.First().Patterns.Should().Equal("*.migration.json");
    }

    [AvaloniaFact]
    public async Task A_DBC_file_is_opened()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        (await picker.PickDbcAsync()).Should().BeNull("the dialog was cancelled");

        dialogs.Answer = Path.Join(Path.GetTempPath(), "bus.dbc");
        (await picker.PickDbcAsync()).Should().Be(dialogs.Answer);

        FilePickerOpenOptions options = dialogs.Asked.Should().BeOfType<FilePickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["DbcCompare_Choose"]);
        options.AllowMultiple.Should().BeFalse();
        options.FileTypeFilter.Should().HaveCount(2).And.Subject.First().Patterns.Should().Contain("*.dbc");
        (await new FilePickerService(() => null, Localizer).PickDbcAsync()).Should().BeNull("there is no window");
    }

    [AvaloniaFact]
    public async Task Several_configurations_can_be_chosen()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        (await picker.PickConfigurationsAsync()).Should().BeEmpty("the dialog was cancelled");

        dialogs.Answer = Path.Join(Path.GetTempPath(), "machine.dcf");
        (await picker.PickConfigurationsAsync()).Should().Equal(dialogs.Answer);

        FilePickerOpenOptions options = dialogs.Asked.Should().BeOfType<FilePickerOpenOptions>().Subject;
        options.Title.Should().Be(Localizer["Migrate_AddConfigurations"]);
        options.AllowMultiple.Should().BeTrue();
        options.FileTypeFilter.Should().HaveCount(2).And.Subject.First().Patterns.Should().Equal("*.dcf", "*.xdc");
    }

    [AvaloniaFact]
    public async Task The_place_for_rules_is_suggested_beside_the_device()
    {
        (FilePickerService picker, Dialogs dialogs) = Create();
        string suggested = Path.Join(Path.GetTempPath(), "valve.migration.json");
        (await picker.PickMigrationRulesLocationAsync(suggested)).Should().BeNull("the dialog was cancelled");

        dialogs.Answer = suggested;
        (await picker.PickMigrationRulesLocationAsync(suggested)).Should().Be(suggested);

        FilePickerSaveOptions options = dialogs.Asked.Should().BeOfType<FilePickerSaveOptions>().Subject;
        options.Title.Should().Be(Localizer["Migrate_RulesLocation"]);
        options.SuggestedFileName.Should().Be("valve.migration.json");
        Path.TrimEndingDirectorySeparator(options.SuggestedStartLocation!.TryGetLocalPath()!).Should().Be(Path.GetDirectoryName(suggested));
        options.ShowOverwritePrompt.Should().BeFalse("the rule is added to a file that is there");

        // A document that was never saved has no folder.
        foreach (string name in new[] { "new.migration.json", string.Empty })
        {
            await picker.PickMigrationRulesLocationAsync(name);
            dialogs.Asked.Should().BeOfType<FilePickerSaveOptions>().Which.SuggestedStartLocation.Should().BeNull();
        }
    }

    [AvaloniaFact]
    public async Task Without_a_window_nothing_is_asked()
    {
        FilePickerService picker = new(() => null, Localizer);

        (await picker.PickConfigurationsAsync()).Should().BeEmpty();
        (await picker.PickMigrationRulesAsync()).Should().BeNull();
        (await picker.PickMigrationRulesLocationAsync("new.migration.json")).Should().BeNull();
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
