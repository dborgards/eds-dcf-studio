using EdsDcfStudio.Core.Diagnostics;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>What the next start says about a run that ended unexpectedly.</summary>
public sealed class CrashReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("studio-crash-").FullName;
    private readonly CrashReportFile _file;

    public CrashReportTests() => _file = new CrashReportFile(Path.Join(_folder, CrashReportFile.FileName));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Without_a_report_nothing_is_said()
    {
        var harness = new Harness(crashReportFile: _file);

        await harness.Main.RestoreSessionAsync();

        harness.About.HasCrashReport.Should().BeFalse();
        harness.About.CrashNote.Should().BeEmpty();
        harness.About.DeleteCrashReportCommand.CanExecute(null).Should().BeFalse();
        harness.Main.StatusText.Should().Be("Ready");
    }

    [Fact]
    public async Task The_next_start_points_to_the_report_in_the_language_of_the_interface()
    {
        WriteReport();
        var harness = new Harness(crashReportFile: _file);

        await harness.Main.RestoreSessionAsync();

        harness.Main.StatusText.Should().Be("EdsDcf Studio ended unexpectedly. The report is in the About panel.");
        harness.About.CrashReport!.Text.Should().Contain("System.InvalidOperationException: broken");
        harness.About.CrashNote.Should().StartWith("EdsDcf Studio ended unexpectedly on ");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.About.CrashNote.Should().StartWith("EdsDcf Studio wurde am ");
    }

    [Fact]
    public async Task A_start_up_file_that_cannot_be_opened_matters_more()
    {
        WriteReport();
        var harness = new Harness(crashReportFile: _file);

        await harness.Main.RestoreSessionAsync([Path.Join(_folder, "missing.eds")]);

        harness.Main.StatusText.Should().Contain("missing.eds");
        harness.About.HasCrashReport.Should().BeTrue();
    }

    [Fact]
    public void Deleting_the_report_removes_the_file_and_the_note()
    {
        WriteReport();
        var harness = new Harness(crashReportFile: _file);

        harness.About.DeleteCrashReportCommand.Execute(null);

        harness.About.HasCrashReport.Should().BeFalse();
        harness.About.CrashNote.Should().BeEmpty();
        File.Exists(_file.FilePath).Should().BeFalse();
    }

    private void WriteReport()
        => _file.TryWrite(Harness.Info, new InvalidOperationException("broken"), new FrozenTime().GetUtcNow()).Should().BeTrue();
}
