using EdsDcfStudio.Core.Diagnostics;

namespace EdsDcfStudio.Core.Tests.Diagnostics;

public sealed class CrashReportFileTests : IDisposable
{
    private static readonly AppInfo Info = new("1.1.0", "3f2c1a9d8e7b6a5f", ".NET 10.0.1", "TestOS 1.0", "Arm64", "1.21.0", "12.2.2");
    private static readonly DateTimeOffset Time = new(2027, 3, 4, 15, 6, 7, TimeSpan.FromHours(1));

    private readonly string _folder = Directory.CreateTempSubdirectory("studio-crash-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_report_lies_beside_the_settings_and_names_the_build_the_time_and_the_error()
    {
        var file = CrashReportFile.Beside(Path.Join(_folder, "new", "settings.json"));

        file.TryWrite(Info, Thrown("first", new FormatException("inner")), Time).Should().BeTrue();

        file.FilePath.Should().Be(Path.Join(_folder, "new", "crash-report.txt"));
        file.Read()!.Text.Should().Contain("EdsDcf Studio 1.1.0")
            .And.Contain("Commit: 3f2c1a9d8e7b6a5f")
            .And.Contain("Time: 2027-03-04 15:06:07 +01:00")
            .And.Contain("System.InvalidOperationException: first")
            .And.Contain("System.FormatException: inner")
            .And.Contain(nameof(Thrown), "the stack trace says where it happened");
    }

    [Fact]
    public void A_later_crash_replaces_the_report()
    {
        var file = new CrashReportFile(Path.Join(_folder, "crash-report.txt"));
        file.TryWrite(Info, Thrown("first"), Time);

        file.TryWrite(Info, Thrown("second"), Time);

        file.Read()!.Text.Should().Contain("second").And.NotContain("first");
    }

    [Fact]
    public void A_deleted_report_is_gone_and_deleting_none_is_fine()
    {
        var file = new CrashReportFile(Path.Join(_folder, "crash-report.txt"));
        file.TryWrite(Info, Thrown("first"), Time);

        file.TryDelete().Should().BeTrue();
        file.Read().Should().BeNull();
        file.TryDelete().Should().BeTrue();
        new CrashReportFile(Path.Join(_folder, "missing", "crash-report.txt")).TryDelete().Should().BeTrue();
    }

    [Fact]
    public void A_report_that_cannot_be_written_causes_no_second_error()
    {
        // A file stands where the directory would have to be.
        string blocked = Path.Join(_folder, "blocked");
        File.WriteAllText(blocked, string.Empty);
        var file = new CrashReportFile(Path.Join(blocked, "crash-report.txt"));

        file.TryWrite(Info, Thrown("first"), Time).Should().BeFalse();
        file.Read().Should().BeNull();
    }

    private static Exception Thrown(string message, Exception? inner = null)
    {
        try
        {
            throw new InvalidOperationException(message, inner);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }
}
