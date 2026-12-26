using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Migration;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class MigrationBatchReportTests
{
    private static readonly Dictionary<ParameterAddress, MigrationDecision> Nothing = [];

    private static MigrationBatchFile[] Files()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "1").Var(0x2001, U16, "1").Var(0x2002, U16, "1"), next = new MigrationDevice().Var(0x2000, U16, "2").Var(0x2002, U16, "1");
        DcfMigration migration = DcfMigration.Analyze(old.Dcf(("0x2001", "7")), null, next.Eds(), []);
        Dictionary<ParameterAddress, MigrationDecision> decided = new() { [At("0x2000")] = new MigrationDecision(MigrationChoice.NewDefault) };
        return
        [
            new(File("a.dcf"), migration, Nothing),
            new(File("b.dcf"), migration, decided),
            new(File("c.dcf"), migration, decided, CreatedName: "c-migrated.dcf"),
            new(File("d.dcf"), null, Nothing, "No node-ID from 1 to 127"),
            new(new ComparedDocument("e.dcf", null, DeviceDescriptionFormat.Dcf), null, Nothing),
        ];

        static ComparedDocument File(string name) => new(name, "/m/" + name, DeviceDescriptionFormat.Dcf);
    }

    private static MigrationBatchReport Report(MigrationBatchFile[] files, string? rules = null)
        => new(new ComparedDocument("next.eds", "/devices/next.eds", DeviceDescriptionFormat.Eds), rules, files, "EdsDcf Studio", "1.7.0", new DateTimeOffset(2026, 12, 25, 20, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Markdown_has_one_row_for_each_file_and_what_was_decided_in_all_of_them()
        => MigrationReportFormats.Render(Report(Files()), ReportFormat.Markdown).Should().Be("""
            # Migration of 5 configurations to next.eds

            - **New version:** /devices/next.eds (EDS)
            - **Rules:** –
            - **Tool:** EdsDcf Studio 1.7.0
            - **Generated:** 2026-12-25T20:00:00Z

            ## Files

            | File | Path | Node-ID | State | Taken over | By rule | To decide | Open | Lost | New |
            | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
            | a.dcf | /m/a.dcf | 5 | Decisions open | 1 | 0 | 1 | 1 | 1 | 0 |
            | b.dcf | /m/b.dcf | 5 | Ready | 1 | 0 | 1 | 0 | 1 | 0 |
            | c.dcf | /m/c.dcf | 5 | Created as c-migrated.dcf | 1 | 0 | 1 | 0 | 1 | 0 |
            | d.dcf | /m/d.dcf | – | No node-ID from 1 to 127 | – | – | – | – | – | – |
            | e.dcf | – | – | Not migrated | – | – | – | – | – | – |

            ## Notes

            | File | Note |
            | --- | --- |
            | a.dcf | There is no old EDS; the default values in the DCF were used. |
            | b.dcf | There is no old EDS; the default values in the DCF were used. |
            | c.dcf | There is no old EDS; the default values in the DCF were used. |

            ## Decisions

            | File | Object | Name | Reason | Old value | Decision | New value |
            | --- | --- | --- | --- | --- | --- | --- |
            | a.dcf | 0x2000:00 | P2000 | Default value changed | 1 | open | – |
            | b.dcf | 0x2000:00 | P2000 | Default value changed | 1 | new default | 2 |
            | c.dcf | 0x2000:00 | P2000 | Default value changed | 1 | new default | 2 |

            ## Values that are lost

            | File | Object | Name | Reason | Old value |
            | --- | --- | --- | --- | --- |
            | a.dcf | 0x2001:00 | P2001 | Not in the new version | 7 |
            | b.dcf | 0x2001:00 | P2001 | Not in the new version | 7 |
            | c.dcf | 0x2001:00 | P2001 | Not in the new version | 7 |

            """.ReplaceLineEndings("\n"));

    [Fact]
    public void Empty_tables_are_left_out()
    {
        string text = MigrationReportFormats.Render(Report([Files()[3]], "/devices/next.migration.json"), ReportFormat.Html);

        text.Should().Contain("/devices/next.migration.json").And.Contain("No node-ID from 1 to 127").And.NotContain("Values that are lost").And.NotContain("Notes");
    }

    [Fact]
    public void Another_format_is_refused()
    {
        Action render = () => MigrationReportFormats.Render(Report(Files()), ReportFormat.Sarif);

        render.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_report_about_an_XDC_names_its_formats()
    {
        MigrationReport.NoteText(new MigrationNote(MigrationNoteKind.NoOldDataSheet), DeviceDescriptionFormat.Xdc).Should().Be("There is no old XDD; the default values in the XDC were used.");
        MigrationReport.NoteText(new MigrationNote(MigrationNoteKind.ParameterValuesDropped), DeviceDescriptionFormat.Xdc).Should().Contain("ApplicationProcess");
    }

    [Fact]
    public void The_PDF_says_the_same()
        => MigrationReportFormats.Document(Report(Files())).ShouldSayWhat(MigrationReportFormats.Render(Report(Files()), ReportFormat.Markdown));
}
