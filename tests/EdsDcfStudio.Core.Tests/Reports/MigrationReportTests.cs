using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Migration;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class MigrationReportTests
{
    private static MigrationReport Report()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "1").Var(0x2001, U16, "1").Var(0x2002, U16, "1").Var(0x2003, U16, "1").Var(0x2004, U16, "1")
            .Var(0x2005, U16, "1").Var(0x2006, U16, "1").Var(0x2007, U16, "1").Mapping(0x1A00, "0x20000010");
        MigrationDevice next = new MigrationDevice().Var(0x2000, U16, "2").Var(0x2001, U16, "1", high: "5").Var(0x2002, U8, "1").Var(0x2003, U16, "1").Var(0x2004, U16, "1", AccessType.ReadOnly)
            .Var(0x2015, U16, "1").Var(0x2007, U16, "1").Mapping(0x1A00, "0x20070010");
        next.Sheet.DeviceInfo.SupportedBaudRates.BaudRate500 = true;
        DeviceDocument dcf = old.Dcf(("0x2001", "9"), ("0x2002", "300"), ("0x2003", "3"), ("0x2004", "4"), ("0x2005", "5"), ("0x2006", "6"), ("0x2007", "7"), ("0x1A00:01", "0x20060010"));
        MigrationRule moved = Rule("0x2005", "0x2015") with { Note = "Renumbered" };
        return new MigrationReport(
            new ComparedDocument("machine.dcf", null, DeviceDescriptionFormat.Dcf, true),
            null,
            new ComparedDocument("next.eds", "/devices/next.eds", DeviceDescriptionFormat.Eds),
            "/devices/next.migration.json",
            DcfMigration.Analyze(dcf, null, next.Eds(), [moved, Rule("0x2003", factor: 0.5m), Rule("0x3000", factor: 2), Rule("0x2006", "0x3001")]),
            new Dictionary<ParameterAddress, MigrationDecision>
            {
                [At("0x2000")] = new(MigrationChoice.NewDefault),
                [At("0x2001")] = new(MigrationChoice.Keep),
                [At("0x2002")] = new(MigrationChoice.Other, "200"),
            },
            "EdsDcf Studio", "1.6.0", new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Markdown_has_the_sums_the_decisions_and_what_is_lost()
        => MigrationReportFormats.Render(Report(), ReportFormat.Markdown).Should().Be("""
            # DCF migration: machine.dcf to next.eds

            - **Configuration:** machine.dcf (DCF, with unsaved changes)
            - **Old version:** –
            - **New version:** /devices/next.eds (EDS)
            - **Rules:** /devices/next.migration.json
            - **Note:** There is no old EDS; the default values in the DCF were used.
            - **Note:** The new version does not support the bit rate of the node, 250 kbit/s.
            - **Note:** A rule moves an object to 0x3001:00, which the new version does not have.
            - **Note:** There is a rule for 0x3000:00, which the DCF does not have.
            - **Tool:** EdsDcf Studio 1.6.0
            - **Generated:** 2026-12-25T09:00:00Z

            ## Result

            | Result | Number |
            | --- | --- |
            | Taken over unchanged | 2 |
            | Changed by a rule | 1 |
            | Default value changed | 1 |
            | Outside the new limits | 1 |
            | Data type changed or does not fit | 1 |
            | Mapping does not fit the new version | 1 |
            | Rule cannot convert the value | 1 |
            | Not in the new version | 1 |
            | Read-only in the new version | 1 |

            ## Decisions

            | Object | Name | Reason | Old value | Old default | New default | Decision | New value |
            | --- | --- | --- | --- | --- | --- | --- | --- |
            | 0x1A00:01 | P1A00 / S1 | Mapping does not fit the new version | 0x20060010 | 0x20000010 | 0x20070010 | open | – |
            | 0x2000:00 | P2000 | Default value changed | 1 | 1 | 2 | new default | 2 |
            | 0x2001:00 | P2001 | Outside the new limits (0 … 5) | 9 | 1 | 1 | old value | 9 |
            | 0x2002:00 | P2002 | Data type changed or does not fit (UNSIGNED16 → UNSIGNED8) | 300 | 1 | 1 | other value | 200 |
            | 0x2003:00 | P2003 | Rule cannot convert the value | 3 | 1 | 1 | open | – |

            ## Changed by a rule

            | Object | Name | Old value | New value | Note |
            | --- | --- | --- | --- | --- |
            | 0x2005:00 → 0x2015:00 | P2015 | 5 | 5 | Renumbered |

            ## Values that are lost

            | Object | Name | Reason | Old value | Old default |
            | --- | --- | --- | --- | --- |
            | 0x2004:00 | P2004 | Read-only in the new version | 4 | 1 |
            | 0x2006:00 | P2006 | Not in the new version | 6 | 1 |

            ## Taken over unchanged

            | Object | Name | Value | Configured |
            | --- | --- | --- | --- |
            | 0x1A00:00 | P1A00 / S0 | 1 | no |
            | 0x2007:00 | P2007 | 7 | yes |

            """.ReplaceLineEndings("\n").Replace("(0 … 5)", "(0\u00A0…\u00A05)", StringComparison.Ordinal));

    [Fact]
    public void Html_names_new_parameters_and_other_devices()
    {
        MigrationDevice old = new(), next = new MigrationDevice().Var(0x2000, U16, null);
        (old.Sheet.DeviceInfo.VendorNumber, next.Sheet.DeviceInfo.VendorNumber) = (1, 2);
        DeviceDocument dcf = old.Dcf();
        dcf.Configuration!.ConnectedModules.Add(1);
        old.Sheet.DeviceInfo.VendorNumber = 3;
        MigrationReport report = Report() with { OldSheet = new ComparedDocument("old.eds", null, DeviceDescriptionFormat.Eds), RulesPath = null, Migration = DcfMigration.Analyze(dcf, old.Eds(), next.Eds(), []) };

        MigrationReportFormats.Render(report, ReportFormat.Html).Should().StartWith("<!DOCTYPE html>").And.Contain("old.eds (EDS)")
            .And.Contain("The old EDS has another vendor").And.Contain("The new EDS has another vendor").And.Contain("the list of modules was not taken over")
            .And.Contain("<h2>New parameters</h2>").And.Contain("<td>0x2000:00</td><td>P2000</td><td>–</td>").And.NotContain("<h2>Decisions</h2>");
    }

    [Fact]
    public void There_is_no_other_format()
        => ((Action)(() => MigrationReportFormats.Render(Report(), ReportFormat.Json))).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void A_mapping_that_follows_a_moved_object_has_no_note()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "1", mappable: true).Mapping(0x1A00, "0x20000010");
        MigrationDevice next = new MigrationDevice().Var(0x2010, U16, "1", mappable: true).Mapping(0x1A00, "0x20100010");
        DcfMigration migration = DcfMigration.Analyze(old.Dcf(), old.Eds(), next.Eds(), [Rule("0x2000", "0x2010")]);

        MigrationReportFormats.Render(Report() with { Migration = migration }, ReportFormat.Markdown).Should().Contain("| 0x1A00:01 | P1A00 / S1 | 0x20000010 | 0x20100010 |  |");
    }

    [Fact]
    public void The_PDF_says_the_same()
        => MigrationReportFormats.Document(Report()).ShouldSayWhat(MigrationReportFormats.Render(Report(), ReportFormat.Markdown));
}
