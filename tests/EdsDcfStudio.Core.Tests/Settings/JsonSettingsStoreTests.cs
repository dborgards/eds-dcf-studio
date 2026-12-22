using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Core.Tests.Settings;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Join(_directory, "nested", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_file_that_is_locked_for_a_moment_does_not_cost_the_preferences()
    {
        var store = new JsonSettingsStore(FilePath);
        store.Save(new AppSettings { Language = "de", Theme = ThemePreference.Dark, RecentFiles = ["a.eds"] });

        AppSettings whileLocked;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            whileLocked = store.Load();
        }

        whileLocked.Language.Should().Be("de", "what was last read or written stands in for a read that fails");
        store.Save(whileLocked with { RecentFiles = ["b.eds"] });
        new JsonSettingsStore(FilePath).Load().Should().Be(new AppSettings { Language = "de", Theme = ThemePreference.Dark, RecentFiles = ["b.eds"] });
    }

    [Fact]
    public void A_file_that_could_never_be_read_is_not_overwritten()
    {
        new JsonSettingsStore(FilePath).Save(new AppSettings { Language = "de" });
        var store = new JsonSettingsStore(FilePath);

        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.Load().Should().Be(new AppSettings());
        }

        store.Save(new AppSettings { Language = "fr" });
        new JsonSettingsStore(FilePath).Load().Language.Should().Be("de");

        // Once it can be read, saving works again.
        store.Save(store.Load() with { Language = "fr" });
        new JsonSettingsStore(FilePath).Load().Language.Should().Be("fr");
    }

    [Fact]
    public void Without_a_file_the_defaults_follow_the_operating_system()
    {
        AppSettings settings = new JsonSettingsStore(FilePath).Load();

        settings.Language.Should().BeNull();
        settings.Theme.Should().Be(ThemePreference.System);
    }

    [Fact]
    public void Saved_settings_are_loaded_again()
    {
        var store = new JsonSettingsStore(FilePath);

        var settings = new AppSettings { Language = "ja", Theme = ThemePreference.Dark, RecentFiles = ["/devices/valve.eds", "/devices/node5.dcf"] };

        store.Save(settings);

        new JsonSettingsStore(FilePath).Load().Should().Be(settings);
    }

    [Fact]
    public void A_damaged_file_yields_the_defaults_instead_of_an_error()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");

        new JsonSettingsStore(FilePath).Load().Should().Be(new AppSettings());
    }

    [Theory]
    [InlineData("""{ "language": "de" }""")]
    [InlineData("""{ "language": "de", "recentFiles": null }""")]
    [InlineData("""{ "language": "de", "recentFiles": [ null, "" ] }""")]
    public void Settings_without_usable_recent_files_load_with_an_empty_list(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);

        AppSettings settings = new JsonSettingsStore(FilePath).Load();

        settings.Language.Should().Be("de");
        settings.RecentFiles.Should().NotBeNull().And.BeEmpty();
    }

    private static AppSettings WithSession() => new()
    {
        Session = new SessionState
        {
            Documents =
            [
                new SessionDocument { FilePath = "/devices/valve.eds", IsTableView = true },
                new SessionDocument { FilePath = "/devices/node5.dcf" },
            ],
            ActiveFile = "/devices/node5.dcf",
        },
    };

    [Fact]
    public void A_saved_session_is_loaded_again()
    {
        new JsonSettingsStore(FilePath).Save(WithSession());

        AppSettings loaded = new JsonSettingsStore(FilePath).Load();

        loaded.Should().Be(WithSession());
        loaded.Session!.Documents.Select(d => (d.FilePath, d.IsTableView)).Should().Equal(
            ("/devices/valve.eds", true),
            ("/devices/node5.dcf", false));
        loaded.Session.ActiveFile.Should().Be("/devices/node5.dcf");
    }

    [Theory]
    [InlineData("""{ "language": "de", "recentFiles": ["/a.eds"] }""")]
    [InlineData("""{ "session": null }""")]
    [InlineData("""{ "session": { "documents": null } }""")]
    [InlineData("""{ "session": { "documents": [ null, { "filePath": "" } ], "activeFile": "x" } }""")]
    public void Settings_from_an_older_version_load_without_a_session(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);

        new JsonSettingsStore(FilePath).Load().Session.Should().BeNull();
    }

    [Fact]
    public void Settings_are_equal_when_their_sessions_are_and_differ_otherwise()
    {
        WithSession().Should().Be(WithSession());
        WithSession().GetHashCode().Should().Be(WithSession().GetHashCode());
        WithSession().Should().NotBe(new AppSettings());
        WithSession().Should().NotBe(WithSession() with { Session = WithSession().Session! with { ActiveFile = "/devices/valve.eds" } });
        WithSession().Should().NotBe(WithSession() with
        {
            Session = new SessionState { Documents = [new SessionDocument { FilePath = "/devices/valve.eds" }], ActiveFile = "/devices/node5.dcf" },
        });
    }

    [Theory]
    [InlineData("""{ "language": "de" }""")]
    [InlineData("""{ "language": "de", "theme": "Dark", "recentFiles": ["/a.eds"] }""")]
    [InlineData("{}")]
    public void Settings_from_before_the_validation_options_load_with_both_on(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);

        AppSettings settings = new JsonSettingsStore(FilePath).Load();

        settings.CheckDeviceProfile.Should().BeTrue();
        settings.ShowReaderDiagnostics.Should().BeTrue();
    }

    [Fact]
    public void The_validation_options_are_saved_and_loaded_again()
    {
        var store = new JsonSettingsStore(FilePath);
        var settings = new AppSettings { CheckDeviceProfile = false, ShowReaderDiagnostics = true };

        store.Save(settings);

        AppSettings loaded = new JsonSettingsStore(FilePath).Load();
        loaded.Should().Be(settings);
        loaded.CheckDeviceProfile.Should().BeFalse();
        loaded.ShowReaderDiagnostics.Should().BeTrue();
        loaded.Should().NotBe(settings with { ShowReaderDiagnostics = false });
    }

    [Fact]
    public void The_folded_problems_panel_is_saved_and_loaded_again()
    {
        var store = new JsonSettingsStore(FilePath);
        var settings = new AppSettings { ProblemsCollapsed = true };

        store.Save(settings);

        AppSettings loaded = new JsonSettingsStore(FilePath).Load();
        loaded.ProblemsCollapsed.Should().BeTrue();
        loaded.Should().Be(settings);
        loaded.Should().NotBe(settings with { ProblemsCollapsed = false });
        new AppSettings().ProblemsCollapsed.Should().BeFalse("the panel is open until it is folded");
    }

    [Fact]
    public void The_zoom_is_saved_and_loaded_again_and_older_settings_show_the_actual_size()
    {
        new JsonSettingsStore(FilePath).Save(new AppSettings { ZoomPercent = 150 });

        AppSettings loaded = new JsonSettingsStore(FilePath).Load();

        loaded.ZoomPercent.Should().Be(150);
        loaded.Should().NotBe(loaded with { ZoomPercent = 100 });

        File.WriteAllText(FilePath, "{}");
        new JsonSettingsStore(FilePath).Load().ZoomPercent.Should().Be(100);
    }

    [Theory]
    [InlineData(int.MinValue, 50)]
    [InlineData(0, 50)]
    [InlineData(54, 50)]
    [InlineData(55, 60)]
    [InlineData(100, 100)]
    [InlineData(104, 100)]
    [InlineData(105, 110)]
    [InlineData(199, 200)]
    [InlineData(int.MaxValue, 200)]
    public void A_zoom_is_brought_to_the_nearest_level(int percent, int level)
        => ZoomLevels.Normalize(percent).Should().Be(level);
}
