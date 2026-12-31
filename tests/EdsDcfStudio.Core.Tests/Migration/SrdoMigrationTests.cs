using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Mapping;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Migration;

public sealed class SrdoMigrationTests
{
    private static MigrationItem Item(DcfMigration migration, string address) => migration.Items.Single(i => i.Source == At(address));

    // The new version has the inverted position elsewhere.
    private static DeviceDocument NewVersion()
    {
        DeviceDocument next = SafetyDevice.Eds();
        CanOpenObject inverted = next.Object(0x6121);
        next.ObjectDictionary.Objects.Remove(0x6121);
        next.ObjectDictionary.OptionalObjects.Remove(0x6121);
        next.ObjectDictionary.OptionalObjects.Add(0x6125);
        next.ObjectDictionary.Objects[0x6125] = new CanOpenObject
        {
            Index = 0x6125,
            ParameterName = inverted.ParameterName,
            ObjectType = inverted.ObjectType,
            DataType = inverted.DataType,
            AccessType = inverted.AccessType,
            SrdoMapping = true,
        };
        next.Sub(0x1381, 2).DefaultValue = "0x61250010";
        next.Sub(0x13FF, 1).DefaultValue = "0x0000";
        return next;
    }

    private static DeviceDocument Create(DcfMigration migration)
        => migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.Keep)));

    [Fact]
    public void A_mapping_follows_a_moved_object_and_its_signature_is_calculated_anew()
    {
        DeviceDocument dcf = SafetyDevice.Dcf();
        dcf.Sub(0x1301, 2).ParameterValue = "40";
        SrdoSignature.Store(dcf, dcf.Srdo(1))!.Apply();
        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), NewVersion(), [Rule("0x6121", "0x6125")]);

        Item(migration, "0x1381:02").Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.ByRule && i.Kept == "0x61250010");
        MigrationItem signature = Item(migration, "0x13FF:01");
        signature.Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.Recalculated && !i.NeedsDecision && !i.IsLost && i.NewValue(null) == null);

        DeviceDocument made = Create(migration);

        made.Srdo(1).Should().Match<Srdo>(s => s.SignatureState == SrdoSignatureState.Matches && s.CycleTime!.Number == 40);
        made.Srdo(1).StoredSignature!.Raw.Should().NotBe(dcf.Srdo(1).StoredSignature!.Raw);
        made.Srdo(2).SignatureState.Should().Be(SrdoSignatureState.Matches);
        MigrationReportFormats.Render(new MigrationReport(new ComparedDocument("a.dcf", null, DeviceDescriptionFormat.Dcf, false), null, new ComparedDocument("b.eds", null, DeviceDescriptionFormat.Eds, false), null, migration, new Dictionary<ParameterAddress, MigrationDecision>(), "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown)
            .Should().Contain("Signatures calculated anew").And.Contain($"| {dcf.Srdo(1).StoredSignature!.Raw} | {made.Srdo(1).StoredSignature!.Raw} |");
    }

    [Fact]
    public void In_an_XDC_the_signature_is_calculated_anew_too()
    {
        var service = new DeviceDocumentService();
        DeviceDocument xdc = service.Convert(SafetyDevice.Dcf()).Document, old = service.Convert(SafetyDevice.Eds()).Document, next = service.Convert(NewVersion()).Document;
        DcfMigration migration = DcfMigration.Analyze(xdc, old, next, [Rule("0x6121", "0x6125")]);

        DeviceDocument made = Create(migration);

        made.Format.Should().Be(DeviceDescriptionFormat.Xdc);
        (made.Sub(0x1381, 2).ParameterValue ?? made.Sub(0x1381, 2).DefaultValue).Should().Be("0x61250010");
        made.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.Matches);
        var file = new MigrationBatchFile(new ComparedDocument("a.xdc", null, DeviceDescriptionFormat.Xdc), migration, new Dictionary<ParameterAddress, MigrationDecision>());
        int byRule = migration.Items.Count(i => i.Outcome == MigrationOutcome.ByRule), anew = migration.Items.Count(i => i.Outcome == MigrationOutcome.Recalculated);
        anew.Should().BePositive();
        string row = MigrationReportFormats.Render(new MigrationBatchReport(new ComparedDocument("b.xdd", null, DeviceDescriptionFormat.Xdd), null, [file], "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown)
            .Split('\n').First(l => l.StartsWith("| a.xdc", StringComparison.Ordinal));
        row.Split('|')[6].Trim().Should().Be($"{byRule + anew}", "a signature counts like what a rule changed, as in the view");
    }

    [Fact]
    public void A_signature_that_was_wrong_is_a_value_like_any_other()
    {
        DeviceDocument dcf = SafetyDevice.Dcf();
        dcf.Sub(0x13FF, 1).ParameterValue = "0x1234";
        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), SafetyDevice.Eds(), []);

        Item(migration, "0x13FF:01").Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.Unchanged && i.Kept == "0x1234");
        Create(migration).Srdo(1).SignatureState.Should().Be(SrdoSignatureState.Differs);
    }

    [Fact]
    public void A_rule_for_a_signature_counts()
    {
        DcfMigration migration = DcfMigration.Analyze(SafetyDevice.Dcf(), SafetyDevice.Eds(), SafetyDevice.Eds(), [Rule("0x13FF:01", values: ("0x5609", "0x0001"))]);

        Item(migration, "0x13FF:01").Kept.Should().Be("0x0001");
    }

    [Theory]
    [InlineData(false, MigrationOutcome.MappingBroken)]
    [InlineData(null, MigrationOutcome.Unchanged)] // the key is not there: nothing forbids it
    public void What_the_new_version_does_not_let_be_mapped_breaks_the_mapping(bool? srdoMapping, MigrationOutcome expected)
    {
        DeviceDocument next = SafetyDevice.Eds();
        next.Object(0x6120).SrdoMapping = false;
        next.Object(0x6120).SrdoMappingSpecified = srdoMapping is not null;
        next.Sub(0x6126, 1).SrdoMappingSpecified = srdoMapping is not null;
        DeviceDocument dcf = SafetyDevice.Dcf();
        dcf.Sub(0x1381, 1).ParameterValue = "0x61200010";
        dcf.Sub(0x1381, 0).ParameterValue = "2"; // an own mapping
        next.Sub(0x1381, 1).DefaultValue = "0";

        Item(DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []), "0x1381:01").Outcome.Should().Be(expected);
    }

    // What counts is the direction the SRDO has in the new version, 0x6120 can only be written there.
    [Theory]
    [InlineData("1", "2", AccessType.ReadWrite, "2", MigrationOutcome.Unchanged)] // a rule turns it round
    [InlineData("2", "2", AccessType.ReadWrite, "1", MigrationOutcome.MappingBroken)]
    [InlineData("2", "1", AccessType.Constant, null, MigrationOutcome.MappingBroken)] // the new version fixes it
    [InlineData("1", "2", AccessType.Constant, null, MigrationOutcome.Unchanged)]
    [InlineData(null, "2", AccessType.ReadWrite, null, MigrationOutcome.MappingBroken)] // a question: 1 as before, or 2
    [InlineData("2", "1", AccessType.ReadWrite, "300", MigrationOutcome.MappingBroken)] // cannot be kept, so 1 it is
    [InlineData("1", "", AccessType.Constant, null, MigrationOutcome.Unchanged)] // it does not say which
    [InlineData("2", null, AccessType.ReadWrite, null, MigrationOutcome.Unchanged)] // not there: nothing says a direction
    public void The_direction_of_an_SRDO_is_the_one_it_is_migrated_to(string? configured, string? newDefault, AccessType access, string? ruled, MigrationOutcome expected)
    {
        DeviceDocument old = SafetyDevice.Eds(), next = SafetyDevice.Eds(), dcf = SafetyDevice.Dcf();
        next.Object(0x6120).AccessType = AccessType.WriteOnly;
        next.Sub(0x1381, 1).DefaultValue = "0";
        old.Sub(0x1301, 1).DefaultValue = "1";
        dcf.Sub(0x1301, 1).ParameterValue = configured;
        dcf.Sub(0x1381, 1).ParameterValue = "0x61200010";
        dcf.Sub(0x1381, 0).ParameterValue = "2";
        (next.Sub(0x1301, 1).DefaultValue, next.Sub(0x1301, 1).AccessType) = (newDefault, access);
        if (newDefault is null)
        {
            next.Object(0x1301).SubObjects.Remove(1);
        }

        MigrationRule[] rules = ruled is null ? [] : [MigrationDevice.Rule("0x1301:01", values: (configured!, ruled))];

        Item(DcfMigration.Analyze(dcf, old, next, rules), "0x1381:01").Outcome.Should().Be(expected);
    }

    // The first pair works in both directions, the second one can only be read.
    private static (DeviceDocument Old, DeviceDocument Next, DeviceDocument Dcf) TwoPairs()
    {
        (DeviceDocument Old, DeviceDocument Next, DeviceDocument Dcf) device = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        foreach (DeviceDocument document in new[] { device.Old, device.Next, device.Dcf })
        {
            (document.Object(0x6120).AccessType, document.Object(0x6121).AccessType) = (AccessType.ReadWrite, AccessType.ReadWrite);
            (document.Object(0x6130).AccessType, document.Object(0x6131).AccessType) = (AccessType.ReadOnly, AccessType.ReadOnly);
            string[] mapping = ["2", "0x61200010", "0x61210010", "0x61300008", "0x61310008"];
            for (byte i = 0; i < mapping.Length; i++)
            {
                document.Sub(0x1381, i).DefaultValue = mapping[i];
                document.Sub(0x1381, i).ParameterValue = null;
            }

            document.Sub(0x1301, 1).DefaultValue = "1";
            document.Sub(0x1301, 1).ParameterValue = null;
        }

        return device;
    }

    private static async Task<(int? Count, SrdoDirection Direction, bool HasWrongAccess)> Migrated(DcfMigration migration, MigrationChoice choice)
    {
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(choice)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            Srdo srdo = reopened.Srdo(1);
            return ((int?)srdo.MappedCount, srdo.Direction, SrdoChecks.Of(reopened, srdo).Any(p => p.Kind == SrdoProblemKind.Access));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_pair_that_can_only_be_sent_is_not_kept_unasked_in_an_SRDO_the_new_version_fixes_to_receive()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        dcf.Sub(0x1381, 0).ParameterValue = "4";
        (next.Sub(0x1301, 1).DefaultValue, next.Sub(0x1301, 1).AccessType) = ("2", AccessType.Constant);
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().NotContain(p => p.Kind == SrdoProblemKind.Access);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);

        migration.Items.Where(i => i.NeedsDecision).Should().ContainSingle().Which.Should()
            .Match<MigrationItem>(i => i.Source == At("0x1381:00") && i.Outcome == MigrationOutcome.MappingBroken && i.Mapping == 0x1381);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((2, SrdoDirection.Receive, false));
        (await Migrated(migration, MigrationChoice.Keep)).Should().Be((4, SrdoDirection.Receive, true));
    }

    // The new version sends both pairs. An SRDO that receives cannot, whatever becomes of its mapping.
    [Theory]
    [InlineData("4", null, 1)] // only the direction differs
    [InlineData("4", "3", 2)] // and the mapping has one place too few
    [InlineData("2", null, 0)] // the first pair can be received
    public async Task A_direction_the_new_mapping_does_not_go_with_is_decided_with_it(string newCount, string? oldCount, int asked)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.ObjectDictionary.Objects.Remove(0x1300); // something else is gone
        next.ObjectDictionary.OptionalObjects.Remove(0x1300);
        next.Sub(0x1381, 0).DefaultValue = newCount;
        old.Sub(0x1381, 0).DefaultValue = newCount;
        (dcf.Sub(0x1301, 1).ParameterValue, dcf.Sub(0x1381, 0).ParameterValue) = ("2", oldCount);
        dcf.Sub(0x1381, 0).DefaultValue = newCount;
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);

        MigrationItem[] open = [.. migration.Items.Where(i => i.NeedsDecision)];
        open.Should().HaveCount(asked).And.OnlyContain(i => i.Mapping == 0x1381);
        open.Any(i => i.Source == At("0x1301:01")).Should().Be(asked > 0);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((asked > 0 ? 4 : 2, asked > 0 ? SrdoDirection.Transmit : SrdoDirection.Receive, false));
    }

    // The mapping was off, stated no number, or was not there. With the new version four entries are on.
    [Theory]
    [InlineData("0", 2)] // the number is a question itself
    [InlineData(null, 1)]
    [InlineData("gone", 1)]
    public async Task A_direction_is_decided_with_a_mapping_that_the_new_version_switches_on(string? oldCount, int asked)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = "4";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1381, 0).DefaultValue = oldCount;
            if (oldCount == "gone")
            {
                document.ObjectDictionary.Objects.Remove(0x1381);
                document.ObjectDictionary.OptionalObjects.Remove(0x1381);
            }
        }

        dcf.Sub(0x1301, 1).ParameterValue = "2";
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().NotContain(p => p.Kind == SrdoProblemKind.Access);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);

        MigrationItem[] open = [.. migration.Items.Where(i => i.NeedsDecision)];
        open.Should().HaveCount(asked).And.OnlyContain(i => i.Mapping == 0x1381 && i.CanKeep == (oldCount == "0")).And.Contain(i => i.Source == At("0x1301:01"));
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((4, SrdoDirection.Transmit, false));
        if (oldCount == "0")
        {
            (await Migrated(migration, MigrationChoice.Keep)).Should().Be((0, SrdoDirection.Receive, false));
        }
    }

    // A direction the new version fixes is the one its own mapping goes with, whatever the old one was set to.
    [Fact]
    public void A_mapping_only_the_new_version_has_goes_with_a_direction_that_is_fixed()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = "4";
        next.Sub(0x1301, 1).AccessType = AccessType.Constant;
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1301, 1).AccessType = AccessType.Constant;
            document.ObjectDictionary.Objects.Remove(0x1381);
            document.ObjectDictionary.OptionalObjects.Remove(0x1381);
        }

        dcf.Sub(0x1301, 1).DefaultValue = "2";

        DcfMigration.Analyze(dcf, old, next, []).Items.Should().NotContain(i => i.NeedsDecision);
    }

    // The mapping of SRDO 1 becomes the one of SRDO 2, which both versions send.
    [Fact]
    public void A_direction_is_decided_with_the_mapping_a_rule_moves_to_its_SRDO()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        old.ObjectDictionary.Objects.Remove(0x1382);
        old.ObjectDictionary.OptionalObjects.Remove(0x1382);
        dcf.ObjectDictionary.Objects.Remove(0x1382);
        dcf.ObjectDictionary.OptionalObjects.Remove(0x1382);
        next.Sub(0x1382, 0).DefaultValue = "2";
        (next.Sub(0x1382, 1).DefaultValue, next.Sub(0x1382, 2).DefaultValue) = ("0x61300008", "0x61310008");
        next.Sub(0x1302, 1).DefaultValue = "1";
        dcf.Sub(0x1302, 1).ParameterValue = "2";

        MigrationRule[] rules = [.. Enumerable.Range(0, 3).Select(n => Rule($"0x1381:0{n}", $"0x1382:0{n}"))];

        DcfMigration.Analyze(dcf, old, next, rules).Items.Single(i => i.Source == At("0x1302:01")).Mapping.Should().Be(0x1381);
    }

    // The mapping of SRDO 2 becomes the one of SRDO 1, whose own one states no number. The direction can be kept with it.
    [Theory]
    [InlineData(null)]
    [InlineData("gone")]
    [InlineData("2")] // or states one that the rule displaces
    public async Task A_direction_can_be_kept_with_a_number_a_rule_moves_to_a_mapping_that_states_none(string? own)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = "4";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1381, 0).DefaultValue = own == "gone" ? null : own;
            document.Sub(0x1382, 0).DefaultValue = "0";
            document.Sub(0x1382, 0).ParameterValue = null;
            if (own == "gone")
            {
                document.Object(0x1381).SubObjects.Remove(0);
            }
        }

        dcf.Sub(0x1301, 1).ParameterValue = "2";
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        Item(migration, "0x1301:01").Should().Match<MigrationItem>(i => i.NeedsDecision && i.CanKeep && i.Mapping == 0x1382);
        (await Migrated(migration, MigrationChoice.Keep)).Should().Be((0, SrdoDirection.Receive, false));
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((4, SrdoDirection.Transmit, false));
    }

    // The number comes from an object that is no mapping, and the old version has no mapping of its own.
    [Theory]
    [InlineData("0", U16, 2, true)] // the other type is a question itself
    [InlineData("0", U8, 0, true)]
    [InlineData("4", U8, 1, false)] // the entries are the ones of the new version
    public async Task A_direction_is_decided_with_a_number_a_rule_moves_from_another_object(string number, ushort type, int asked, bool canKeep)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = "4";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.ObjectDictionary.Objects.Remove(0x1381);
            document.ObjectDictionary.OptionalObjects.Remove(0x1381);
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entries", ObjectType = 7, DataType = type, AccessType = AccessType.ReadWrite, DefaultValue = "1" };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = number;
        dcf.Sub(0x1301, 1).ParameterValue = "2";
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x2100", "0x1381:00")]);

        MigrationItem[] open = [.. migration.Items.Where(i => i.NeedsDecision)];
        open.Should().HaveCount(asked).And.OnlyContain(i => i.Mapping == 0x1381 && i.CanKeep == canKeep);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((asked > 0 ? 4 : 0, asked > 0 ? SrdoDirection.Transmit : SrdoDirection.Receive, false));
        if (canKeep)
        {
            (await Migrated(migration, MigrationChoice.Keep)).Should().Be((0, SrdoDirection.Receive, false));
        }
    }

    // Only the number of SRDO 2 goes to SRDO 1. It would count the second pair there, which cannot be received.
    [Fact]
    public async Task A_number_from_another_mapping_does_not_count_the_entries_that_stay()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1382, 0).DefaultValue = "4";
            document.Sub(0x1382, 0).ParameterValue = null;
        }

        dcf.Sub(0x1301, 1).ParameterValue = "2";
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().NotContain(p => p.Kind == SrdoProblemKind.Access);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        Item(migration, "0x1382:00").Should().Match<MigrationItem>(i => i.NeedsDecision && !i.CanKeep && i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((2, SrdoDirection.Receive, false));
    }

    // The mapping was off and its first entry emptied. Whatever number arrives from SRDO 2, the one that is
    // there in the end could count the empty place, so the mapping can only be the one of the new version.
    [Theory]
    [InlineData("2", null, null)] // the number of the new version, nothing to ask about it
    [InlineData("1", 2, null)] // the rule doubles it
    [InlineData(null, null, null)] // no number arrives
    [InlineData("many", null, null)]
    [InlineData("many", 2, null)] // nothing to convert
    [InlineData("0", 1, null)] // the number of the new version could still become it
    [InlineData("0", 1, "fixed")] // the new version does not let the number be set
    [InlineData("2", null, "moved")] // a rule moves the empty entry to the second place
    public async Task A_number_from_another_mapping_does_not_switch_on_the_entries_that_stay(string? moved, int? factor, string? variant)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1382, 0).DefaultValue = factor is null ? moved : null;
            document.Sub(0x1382, 0).ParameterValue = null;
        }

        next.Sub(0x1381, 0).AccessType = variant == "fixed" ? AccessType.Constant : AccessType.ReadWrite;
        dcf.Sub(0x1382, 0).ParameterValue = factor is null ? null : moved;
        (dcf.Sub(0x1381, 0).ParameterValue, dcf.Sub(0x1381, 1).ParameterValue) = ("0", "0");
        MigrationRule[] rules = [Rule("0x1382:00", "0x1381:00", factor), .. variant == "moved" ? new[] { Rule("0x1381:01", "0x1381:02") } : []];
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, rules);

        Item(migration, "0x1381:01").Should().Match<MigrationItem>(i => i.NeedsDecision && !i.CanKeep && i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((2, SrdoDirection.Transmit, false));
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    // Only the numbers change places. The four entries of SRDO 1 do not fit SRDO 2, so its number becomes the one
    // of the new version, which counts the place that was emptied there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // and a rule moves the emptied entry to the second place
    public async Task A_number_that_is_replaced_where_it_arrives_does_not_count_what_stays_there(bool isMoved)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue) = ("0", "0");
        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        MigrationRule[] rules = [Rule("0x1381:00", "0x1382:00"), Rule("0x1382:00", "0x1381:00"), .. isMoved ? new[] { Rule("0x1382:01", "0x1382:02") } : []];
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, rules);

        Item(migration, "0x1382:00").Should().Match<MigrationItem>(i => !i.IsDefaultOnly);
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? MigrationChoice.Keep : MigrationChoice.NewDefault)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            string?[] entries = [.. new byte[] { 1, 2 }.Select(s => reopened.Sub(0x1382, s)).Select(s => string.IsNullOrEmpty(s.ParameterValue) ? s.DefaultValue : s.ParameterValue)];
            entries.Should().Equal("0x61260110", "0x61270110");
            ((int?)reopened.Srdo(2).MappedCount).Should().Be(2);
            SrdoChecks.Of(reopened, reopened.Srdo(2)).Should().BeEmpty();
            ((int?)reopened.Srdo(1).MappedCount).Should().Be(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Only the numbers change places, and SRDO 1 was off: its 0 can be kept in SRDO 2. Who takes the number of the
    // new version instead gets its entries with it.
    [Theory]
    [InlineData(false, MigrationChoice.Keep, 0)]
    [InlineData(true, MigrationChoice.Keep, 0)]
    [InlineData(false, MigrationChoice.NewDefault, 2)]
    [InlineData(true, MigrationChoice.NewDefault, 2)]
    public async Task A_number_that_can_be_kept_where_it_arrives_is_decided_with_what_stays_there(bool isMoved, MigrationChoice choice, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue) = ("0", "0");
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1381, 0).DefaultValue, document.Sub(0x1381, 0).ParameterValue) = ("0", null);
        }

        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        MigrationRule[] rules = [Rule("0x1381:00", "0x1382:00"), Rule("0x1382:00", "0x1381:00"), .. isMoved ? new[] { Rule("0x1382:01", "0x1382:02") } : []];
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, rules);

        Item(migration, "0x1381:00").Should().Match<MigrationItem>(i => i.NeedsDecision && i.CanKeep && !i.IsDefaultOnly);
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(choice)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            ((int?)reopened.Srdo(2).MappedCount).Should().Be(count);
            SrdoChecks.Of(reopened, reopened.Srdo(2)).Should().BeEmpty();
            ((int?)reopened.Srdo(1).MappedCount).Should().Be(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The number of SRDO 2 goes to SRDO 1 and none comes back: SRDO 2 has the number of the new version, which
    // counts the place that was emptied while it was off.
    [Theory]
    [InlineData(MigrationChoice.Keep)]
    [InlineData(MigrationChoice.NewDefault)]
    public async Task A_mapping_whose_number_goes_elsewhere_does_not_keep_what_the_new_number_counts(MigrationChoice choice)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue) = ("0", "0");
        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        Item(migration, "0x1382:01").Should().Match<MigrationItem>(i => i.NeedsDecision && i.IsDefaultOnly && i.Mapping == 0x1382);
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? choice : MigrationChoice.NewDefault)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            string?[] entries = [.. new byte[] { 1, 2 }.Select(s => reopened.Sub(0x1382, s)).Select(s => string.IsNullOrEmpty(s.ParameterValue) ? s.DefaultValue : s.ParameterValue)];
            entries.Should().Equal("0x61260110", "0x61270110");
            ((int?)reopened.Srdo(2).MappedCount).Should().Be(2);
            SrdoChecks.Of(reopened, reopened.Srdo(2)).Should().BeEmpty();
            SrdoChecks.Of(reopened, reopened.Srdo(1)).Should().BeEmpty();
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Every answer that can be given, saved and opened again: what the two SRDOs count and whether they pass.
    private static async Task<(int? First, int? Second, SrdoDirection Direction, bool IsValid)> Reopened(DcfMigration migration, MigrationChoice choice)
    {
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? choice : MigrationChoice.NewDefault)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            (Srdo first, Srdo second) = (reopened.Srdo(1), reopened.Srdo(2));
            return ((int?)first.MappedCount, (int?)second.MappedCount, second.Direction, !SrdoChecks.Of(reopened, first).Concat(SrdoChecks.Of(reopened, second)).Any());
        }
        finally
        {
            File.Delete(path);
        }
    }

    // No rule at all: the new version names another inverted object for the one the configuration maps, and has
    // another pair itself. The pair of the configuration is none there.
    [Fact]
    public async Task A_pair_that_the_new_version_does_not_pair_is_replaced()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 1).ParameterValue, dcf.Sub(0x1382, 2).ParameterValue) = ("0x61260110", "0x61270110");
        next.Sub(0x6126, 1).InvertedSrad = "0x612100";
        (next.Sub(0x1382, 1).DefaultValue, next.Sub(0x1382, 2).DefaultValue) = ("0x61200010", "0x61210010");
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);

        MigrationItem[] entries = [Item(migration, "0x1382:01"), Item(migration, "0x1382:02")];
        entries.Should().OnlyContain(i => i.NeedsDecision && !i.CanKeep);
        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, MigrationChoice.Keep);
        (second, isValid).Should().Be((2, true));
    }

    // The direction is the only thing asked, and what is wrong with keeping it is the mapping.
    [Fact]
    public void A_direction_that_does_not_go_with_the_mapping_says_so()
    {
        DcfMigration migration = DcfMigration.Analyze(SafetyDevice.Dcf(), SafetyDevice.Eds(), SafetyDevice.Eds(), [Rule("0x1301:01", values: ("1", "2"))]);

        Item(migration, "0x1301:01").Should().Match<MigrationItem>(i => i.NeedsDecision && i.CanKeep && i.Outcome == MigrationOutcome.MappingBroken);
    }

    // The number of SRDO 2 goes to SRDO 1, and a variable becomes the number of SRDO 2. What the variable says
    // counts there: 2 switches on the place that was emptied while the SRDO was off, 0 leaves it off.
    [Theory]
    [InlineData("2", MigrationChoice.Keep, 2)]
    [InlineData("2", MigrationChoice.NewDefault, 2)]
    [InlineData("0", MigrationChoice.Keep, 0)]
    public async Task A_number_from_a_variable_does_not_switch_on_what_was_left_empty(string number, MigrationChoice choice, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue) = ("0", "0");
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entries", ObjectType = 7, DataType = U8, AccessType = AccessType.ReadWrite, DefaultValue = "2" };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = number;
        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00"), Rule("0x2100", "0x1382:00")]);

        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, choice);
        (second, isValid).Should().Be((count, true));
    }

    // The variable says a number the places of the new version cannot be counted with: more than there are, half
    // a pair, or two where the new version leaves them empty. The number is then the one of the new version, and
    // that is asked.
    [Theory]
    [InlineData("2", "4", false, 2)]
    [InlineData("2", "129", false, 2)] // more than an SRDO can count at all
    [InlineData("2", "1", false, 2)]
    [InlineData("0", "2", true, 0)]
    public async Task A_number_from_a_variable_that_the_places_do_not_go_with_is_replaced(string standard, string number, bool isOff, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        dcf.Sub(0x1382, 0).ParameterValue = "0";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entries", ObjectType = 7, DataType = U8, AccessType = AccessType.ReadWrite, DefaultValue = standard };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = number;
        foreach (byte place in new byte[] { 0, 1, 2 }.Where(_ => isOff))
        {
            next.Sub(0x1382, place).DefaultValue = "0";
        }

        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        SrdoChecks.Of(next, next.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00"), Rule("0x2100", "0x1382:00")]);

        Item(migration, "0x2100:00").Should().Match<MigrationItem>(i => i.NeedsDecision && i.IsDefaultOnly && i.Mapping == 0x1382);
        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, MigrationChoice.Keep);
        (second, isValid).Should().Be((count, true));
    }

    // The variable counts a second pair that the new version has and leaves off. The 4 is taken only where the two
    // entries are a pair: of the same length, and the second the one the first names as its inverted one.
    [Theory]
    [InlineData("0x61300008", "0x62010008", 2)]
    [InlineData("0x61310008", "0x61210010", 2)]
    [InlineData("0x61300008", "0x61310008", 4)]
    public async Task A_number_from_a_variable_does_not_switch_on_two_entries_that_are_no_pair(string plain, string inverted, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        dcf.Sub(0x1382, 0).ParameterValue = "0";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entries", ObjectType = 7, DataType = U8, AccessType = AccessType.ReadWrite, DefaultValue = "2" };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = "4";
        foreach ((byte place, string entry) in new[] { ((byte)3, plain), ((byte)4, inverted) })
        {
            next.Object(0x1382).SubObjects[place] = new CanOpenSubObject { SubIndex = place, ParameterName = $"Entry {place}", ObjectType = 7, DataType = U32, AccessType = AccessType.ReadWrite, DefaultValue = entry };
        }

        next.Object(0x1382).SubNumber = 5;
        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        SrdoChecks.Of(next, next.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00"), Rule("0x2100", "0x1382:00")]);

        Item(migration, "0x2100:00").IsDefaultOnly.Should().Be(count == 2);
        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, MigrationChoice.Keep);
        (second, isValid).Should().Be((count, true));
    }

    // The number of SRDO 2 goes to SRDO 1 and none comes back, so SRDO 2 sends the pair of the new version. It
    // was set to receive, which that pair cannot: the direction is replaced with the pair, also where the
    // places have the values of the new version already.
    [Theory]
    [InlineData(true, MigrationChoice.Keep)]
    [InlineData(true, MigrationChoice.NewDefault)]
    [InlineData(false, MigrationChoice.Keep)]
    [InlineData(false, MigrationChoice.NewDefault)]
    public async Task A_mapping_whose_number_goes_elsewhere_does_not_keep_a_direction_its_new_pair_cannot_have(bool isOwn, MigrationChoice choice)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1302, 1).ParameterValue, dcf.Sub(0x1382, 0).ParameterValue) = ("2", "0");
        if (isOwn)
        {
            (dcf.Sub(0x1382, 1).ParameterValue, dcf.Sub(0x1382, 2).ParameterValue) = ("0x62000008", "0x62010008");
        }

        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        SrdoChecks.Of(next, next.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        Item(migration, "0x1302:01").Should().Match<MigrationItem>(i => i.NeedsDecision && i.IsDefaultOnly && i.Mapping == 0x1382);
        (int? _, int? second, SrdoDirection direction, bool isValid) = await Reopened(migration, choice);
        (second, direction, isValid).Should().Be((2, SrdoDirection.Transmit, true));
    }

    // The numbers change places, and a variable becomes the first entry of SRDO 1. The variable is the question;
    // the number becomes one only with it. Who takes the new version gets the pair of SRDO 2 with its number.
    [Theory]
    [InlineData(MigrationChoice.Keep, 0)]
    [InlineData(MigrationChoice.NewDefault, 2)]
    public async Task A_number_that_is_asked_about_only_with_its_mapping_is_decided_with_what_stays_where_it_arrives(MigrationChoice choice, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1381, 0).ParameterValue, dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue) = ("0", "0", "0");
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entry", ObjectType = 7, DataType = U32, AccessType = AccessType.ReadWrite, DefaultValue = "0x61210010" };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = "0x61210010";
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Concat(SrdoChecks.Of(dcf, dcf.Srdo(2))).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1381:00", "0x1382:00"), Rule("0x1382:00", "0x1381:00"), Rule("0x2100", "0x1381:01")]);

        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, choice);
        (second, isValid).Should().Be((count, true));
    }

    // The number of SRDO 1 goes to SRDO 2, whose own number goes on to a third: none of them comes back.
    [Theory]
    [InlineData(MigrationChoice.Keep, 0)]
    [InlineData(MigrationChoice.NewDefault, 2)]
    public async Task A_number_that_arrives_where_the_number_goes_on_is_decided_with_what_stays_there(MigrationChoice choice, int count)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1382, 0).ParameterValue, dcf.Sub(0x1382, 1).ParameterValue, dcf.Sub(0x1383, 0).ParameterValue) = ("0", "0", "0");
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1381, 0).DefaultValue, document.Sub(0x1381, 0).ParameterValue) = ("0", null);
        }

        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1381:00", "0x1382:00"), Rule("0x1382:00", "0x1383:00")]);

        (int? _, int? second, SrdoDirection _, bool isValid) = await Reopened(migration, choice);
        (second, isValid).Should().Be((count, true));
    }

    // The entry was fixed and can now be set. Nothing is written for it: it starts with what the new version has.
    [Theory]
    [InlineData(AccessType.Constant)]
    [InlineData(AccessType.ReadWrite)]
    public async Task A_number_from_another_mapping_can_be_kept_over_an_entry_that_is_no_longer_fixed(AccessType before)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1381, 0).ParameterValue, dcf.Sub(0x1382, 0).ParameterValue) = ("0", "0");
        (old.Sub(0x1381, 1).AccessType, dcf.Sub(0x1381, 1).AccessType) = (before, before);
        next.Sub(0x1381, 0).DefaultValue = "2";
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        migration.Items.Should().NotContain(i => i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.Keep)).Count.Should().Be(0);
    }

    // The new version fixes the entries at other values. What the configuration has there is not written, whether
    // it states the old default or not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_number_from_another_mapping_can_be_kept_over_entries_that_are_fixed_anew(bool isStated)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        (dcf.Sub(0x1381, 0).ParameterValue, dcf.Sub(0x1382, 0).ParameterValue) = ("0", "0");
        if (isStated)
        {
            (dcf.Sub(0x1381, 1).ParameterValue, dcf.Sub(0x1381, 2).ParameterValue) = ("0x61200010", "0x61210010");
        }

        next.Sub(0x1381, 0).DefaultValue = "2";
        (next.Sub(0x1381, 1).DefaultValue, next.Sub(0x1381, 1).AccessType) = ("0x61300008", AccessType.Constant);
        (next.Sub(0x1381, 2).DefaultValue, next.Sub(0x1381, 2).AccessType) = ("0x61310008", AccessType.Constant);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        migration.Items.Should().NotContain(i => i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.Keep)).Count.Should().Be(0);
    }

    // The new version does not use its mapping, and fixes an entry in it that names no object.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void A_number_from_another_mapping_does_not_switch_on_an_entry_that_is_fixed_and_of_no_use(bool isFixed, bool isStated)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1382, 0).DefaultValue, document.Sub(0x1382, 0).ParameterValue) = ("2", null);
        }

        dcf.Sub(0x1381, 1).ParameterValue = isStated ? "0x61200010" : null;
        next.Sub(0x1381, 0).DefaultValue = "0";
        (next.Sub(0x1381, 1).DefaultValue, next.Sub(0x1381, 1).AccessType) = ("0x70000010", isFixed ? AccessType.Constant : AccessType.ReadWrite);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? MigrationChoice.Keep : MigrationChoice.NewDefault)));
        ((int?)made.Srdo(1).MappedCount).Should().Be(0);
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    // The new version fixes the entries, and they are the ones the configuration has. Nothing is written there.
    [Fact]
    public async Task A_number_from_another_mapping_can_be_kept_over_entries_that_are_fixed_as_they_were()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1382, 0).DefaultValue, document.Sub(0x1382, 0).ParameterValue) = ("0", null);
        }

        (next.Sub(0x1381, 1).AccessType, next.Sub(0x1381, 2).AccessType) = (AccessType.Constant, AccessType.Constant);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00")]);

        migration.Items.Should().NotContain(i => i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.Keep)).Should().Be((0, SrdoDirection.Transmit, false));
    }

    // The number comes from SRDO 2 and the first entry from an object that is no mapping, where it was emptied.
    [Theory]
    [InlineData("2")]
    [InlineData("4")]
    public async Task A_number_from_another_mapping_does_not_count_an_entry_from_elsewhere(string newCount)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = newCount;
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Sub(0x1382, 0).DefaultValue = "2";
            document.Sub(0x1382, 0).ParameterValue = null;
            document.ObjectDictionary.Objects[0x2100] = new CanOpenObject { Index = 0x2100, ParameterName = "Entry", ObjectType = 7, DataType = U32, AccessType = AccessType.ReadWrite, DefaultValue = "0x61200010" };
            document.ObjectDictionary.ManufacturerObjects.Add(0x2100);
        }

        dcf.Object(0x2100).ParameterValue = "0";
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:00", "0x1381:00"), Rule("0x2100", "0x1381:01")]);

        Item(migration, "0x2100:00").Should().Match<MigrationItem>(i => i.NeedsDecision && !i.CanKeep && i.IsDefaultOnly);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((int.Parse(newCount, CultureInfo.InvariantCulture), SrdoDirection.Transmit, false));
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        (made.Sub(0x1381, 1).ParameterValue ?? made.Sub(0x1381, 1).DefaultValue).Should().Be("0x61200010");
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    // An entry of SRDO 2 that is not in use there, and emptied, goes to SRDO 1 alone.
    [Theory]
    [InlineData("2", 1, true, false)]
    [InlineData("4", 1, true, false)]
    [InlineData("2", 3, false, false)] // a place that is not counted
    [InlineData("2", 1, true, true)]
    [InlineData("4", 1, true, true)]
    public async Task An_entry_from_another_mapping_does_not_replace_one_that_is_in_use(string newCount, int place, bool isAsked, bool isNumberMoved)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Sub(0x1381, 0).DefaultValue = newCount;
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1382, 0).DefaultValue, document.Sub(0x1382, 0).ParameterValue) = (isNumberMoved ? "1" : "0", null);
            (document.Sub(0x1382, 2).DefaultValue, document.Sub(0x1382, 2).ParameterValue) = ("0x61200010", null);
        }

        dcf.Sub(0x1382, 2).ParameterValue = "0";
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().BeEmpty();
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:02", $"0x1381:0{place}"), .. isNumberMoved ? new[] { Rule("0x1382:00", "0x1381:00") } : []]);

        Item(migration, "0x1382:02").Should().Match<MigrationItem>(i => i.NeedsDecision == isAsked && i.IsDefaultOnly == isAsked);
        (await Migrated(migration, MigrationChoice.NewDefault)).Should().Be((int.Parse(newCount, CultureInfo.InvariantCulture), SrdoDirection.Transmit, false));
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        (made.Sub(0x1381, 1).ParameterValue ?? made.Sub(0x1381, 1).DefaultValue).Should().Be("0x61200010");
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    // The number and the first entry of SRDO 1 go to SRDO 2 together. Neither mapping is in use, and both are emptied
    // where they are not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_entry_that_comes_with_its_number_does_not_stay_where_the_number_does_not(bool isWholeMapping)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            foreach (ushort mapping in new ushort[] { 0x1381, 0x1382 })
            {
                (document.Sub(mapping, 0).DefaultValue, document.Sub(mapping, 0).ParameterValue) = ("0", null);
            }
        }

        (dcf.Sub(0x1381, 1).ParameterValue, dcf.Sub(0x1382, 2).ParameterValue) = ("0", "0");
        SrdoChecks.Of(dcf, dcf.Srdo(2)).Should().BeEmpty();
        SrdoChecks.Of(next, next.Srdo(2)).Should().BeEmpty();
        MigrationRule[] rules = [Rule("0x1381:00", "0x1382:00"), Rule("0x1381:01", "0x1382:01"), .. isWholeMapping ? new[] { Rule("0x1381:02", "0x1382:02") } : []];
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, rules);

        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        string?[] entries = [.. new byte[] { 0, 1, 2 }.Select(s => made.Sub(0x1382, s).ParameterValue ?? made.Sub(0x1382, s).DefaultValue)];
        // A mapping that moves as a whole arrives as it was: not in use.
        entries.Should().Equal(isWholeMapping ? ["0", "0", "0x61210010"] : ["2", "0x61260110", "0x61270110"]);
        SrdoChecks.Of(made, made.Srdo(2)).Should().BeEmpty();
    }

    // SRDO 1 and 2 change places. What SRDO 1 had does not fit SRDO 2, what SRDO 2 had fits SRDO 1 and its direction.
    [Theory]
    [InlineData(null)]
    [InlineData("0")] // switched off
    public void A_mapping_that_changes_places_with_one_that_does_not_fit_can_be_kept(string? number)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = (SafetyDevice.Eds(), SafetyDevice.Eds(), SafetyDevice.Dcf());
        foreach (DeviceDocument document in new[] { old, next, dcf })
        {
            AccessType first = document == next ? AccessType.ReadOnly : AccessType.ReadWrite;
            (document.Object(0x6120).AccessType, document.Object(0x6121).AccessType) = (first, first);
            (document.Object(0x6130).AccessType, document.Object(0x6131).AccessType) = (AccessType.ReadWrite, AccessType.ReadWrite);
            string[] mapping = [document == next ? "2" : "4", "0x61200010", "0x61210010", "0x61300008", "0x61310008"];
            for (byte i = 0; i < mapping.Length; i++)
            {
                (document.Sub(0x1381, i).DefaultValue, document.Sub(0x1381, i).ParameterValue) = (mapping[i], null);
            }

            (document.Sub(0x1301, 1).DefaultValue, document.Sub(0x1301, 1).ParameterValue) = ("1", null);
        }

        dcf.Sub(0x1301, 1).ParameterValue = "2";
        (dcf.Sub(0x1382, 1).ParameterValue, dcf.Sub(0x1382, 2).ParameterValue) = ("0x61300008", "0x61310008");
        dcf.Sub(0x1382, 0).ParameterValue = number;
        SrdoChecks.Of(dcf, dcf.Srdo(1)).Should().BeEmpty();
        SrdoChecks.Of(next, next.Srdo(1)).Should().BeEmpty();
        MigrationRule[] rules = [.. new[] { "00", "01", "02" }.SelectMany(s => new[] { Rule($"0x1381:{s}", $"0x1382:{s}"), Rule($"0x1382:{s}", $"0x1381:{s}") })];
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, rules);

        migration.Items.Where(i => i.Source is { Index: 0x1382 }).Should().NotContain(i => i.IsDefaultOnly || !i.CanKeep || i.Mapping == 0x1381);
        Dictionary<ParameterAddress, MigrationDecision> decisions = migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? MigrationChoice.Keep : MigrationChoice.NewDefault));
        DeviceDocument made = migration.Create(new DeviceDocumentService(), decisions);
        string?[] entries = [.. new byte[] { 1, 2 }.Select(s => made.Sub(0x1381, s).ParameterValue ?? made.Sub(0x1381, s).DefaultValue)];
        entries.Should().Equal("0x61300008", "0x61310008");
        (made.Sub(0x1381, 0).ParameterValue ?? made.Sub(0x1381, 0).DefaultValue).Should().Be(number ?? "2");
        made.Srdo(1).Direction.Should().Be(SrdoDirection.Receive);
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    // The entry belongs to the mapping it arrives in only, also where the one it comes from is asked about.
    [Fact]
    public void An_entry_that_went_to_another_mapping_does_not_bind_the_one_it_came_from()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            (document.Sub(0x1382, 0).DefaultValue, document.Sub(0x1382, 0).ParameterValue) = ("1", null);
            (document.Sub(0x1382, 2).DefaultValue, document.Sub(0x1382, 2).ParameterValue) = ("0x61200010", null);
        }

        dcf.Sub(0x1382, 2).ParameterValue = "0";
        dcf.Sub(0x1382, 1).ParameterValue = "0x61270110";
        next.ObjectDictionary.Objects.Remove(0x6127);
        (next.Sub(0x1382, 0).DefaultValue, next.Sub(0x1382, 2).DefaultValue) = ("1", "0x61210010");
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, [Rule("0x1382:02", "0x1381:01")]);

        Item(migration, "0x1382:02").Should().Match<MigrationItem>(i => i.Mapping == 0x1381 && i.IsDefaultOnly);
        Item(migration, "0x1382:01").Should().Match<MigrationItem>(i => i.NeedsDecision && i.Mapping == 0x1382 && i.CanKeep);
    }

    // Nothing of the old mapping that differs from the new version is in a place that is counted: one entry
    // leaves the mapping, one loses its place to another, and that one comes from behind the number.
    [Fact]
    public void A_number_from_another_mapping_is_taken_where_nothing_else_stays()
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        MigrationRule[] rules = [Rule("0x1382:00", "0x1381:00"), Rule("0x1381:02", "0x1382:01"), Rule("0x1381:04", "0x1381:03")];

        DcfMigration.Analyze(dcf, old, next, rules).Items.Where(i => i.IsDefaultOnly).Select(i => i.Target?.Index).Should().NotContain((ushort)0x1381);
    }

    // What the new version has in use itself and does not work in its own direction either is its own matter.
    [Theory]
    [InlineData(null, "0x61300008")] // no number of entries
    [InlineData("many", "0x61300008")]
    [InlineData("4", "0")] // an empty place
    [InlineData("4", "0x62000010")] // cannot be mapped at all
    public void A_direction_is_taken_over_where_the_new_mapping_does_not_speak_against_it(string? count, string entry)
    {
        (DeviceDocument old, DeviceDocument next, DeviceDocument dcf) = TwoPairs();
        next.Object(0x6131).AccessType = AccessType.ReadWrite;
        (next.Object(0x6200).SrdoMapping, next.Object(0x6200).SrdoMappingSpecified) = (false, true);
        foreach (DeviceDocument document in new[] { old, next, dcf })
        {
            document.Sub(0x1381, 0).DefaultValue = count;
            document.Sub(0x1381, 3).DefaultValue = entry;
        }

        dcf.Sub(0x1301, 1).ParameterValue = "2";

        DcfMigration.Analyze(dcf, old, next, []).Items.Should().NotContain(i => i.Source!.Value.Index == 0x1301 && i.NeedsDecision);
        next.Object(0x1301).SubObjects.Remove(1);
        DcfMigration.Analyze(dcf, old, next, []).Items.Should().NotContain(i => i.Source!.Value.Index == 0x1381 && i.Outcome == MigrationOutcome.MappingBroken);
    }

    // The communication parameter says the direction: 1 sends, 2 receives.
    [Theory]
    [InlineData("1", "0x61200010", MigrationOutcome.MappingBroken)]
    [InlineData("2", "0x61200010", MigrationOutcome.Unchanged)]
    [InlineData("1", "0x00060010", MigrationOutcome.Unchanged)] // a gap
    public void An_object_that_can_only_be_written_breaks_the_mapping_of_an_SRDO_that_is_sent(string direction, string entry, MigrationOutcome expected)
    {
        DeviceDocument next = SafetyDevice.Eds(), dcf = SafetyDevice.Dcf();
        (next.Object(0x6120).AccessType, next.Object(0x6121).AccessType) = (AccessType.WriteOnly, AccessType.ReadWrite);
        next.Sub(0x1381, 1).DefaultValue = "0";
        dcf.Sub(0x1301, 1).ParameterValue = direction;
        dcf.Sub(0x1381, 1).ParameterValue = entry;
        dcf.Sub(0x1381, 0).ParameterValue = "2";

        Item(DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []), "0x1381:01").Outcome.Should().Be(expected);
    }

    [Fact]
    public void An_own_mapping_the_new_version_has_no_place_for_is_replaced_as_a_whole()
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        (dcf.Sub(0x1381, 1).ParameterValue, dcf.Sub(0x1381, 3).ParameterValue) = ("0x61300010", "0x61200010");
        (next.Sub(0x1381, 0).DefaultValue, next.Object(0x1381).SubNumber) = ("2", 3);
        next.Object(0x1381).SubObjects.Remove(3);
        next.Object(0x1381).SubObjects.Remove(4);

        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []);
        MigrationItem[] asked = [.. migration.Items.Where(i => i.Source?.Index == 0x1381 && i.NeedsDecision)];

        asked.Should().NotBeEmpty().And.OnlyContain(i => i.Outcome == MigrationOutcome.MappingBroken && !i.CanKeep);
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        made.Srdo(1).Pairs.Should().ContainSingle();
        SrdoChecks.Of(made, made.Srdo(1)).Should().BeEmpty();
    }

    private static readonly Dictionary<ParameterAddress, MigrationDecision> Undecided = [];

    private static Dictionary<ParameterAddress, MigrationDecision> NewDefaults(DcfMigration migration)
        => migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault));

    // 0xA5 says that somebody confirmed the parameters the device had then.
    [Theory]
    [InlineData(null)]
    [InlineData("0x00")]
    public void The_confirmation_of_the_old_parameters_is_not_taken_over(string? newDefault)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        dcf.Object(0x13FE).ParameterValue = "0xA5";
        next.Object(0x13FE).DefaultValue = newDefault;
        next.Sub(0x1301, 2).DefaultValue = "40";
        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []);

        Item(migration, "0x13FE").Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.ConfirmationDropped && i.IsLost && !i.NeedsDecision && i.NewValue(null) == newDefault);

        DeviceDocument made = migration.Create(new DeviceDocumentService(), NewDefaults(migration));
        (made.Object(0x13FE).ParameterValue ?? made.Object(0x13FE).DefaultValue).Should().Be(newDefault);
        Render(migration, NewDefaults(migration)).Should().Contain("Confirmation of the old parameters; only the device confirms the new ones");
    }

    [Theory]
    [InlineData("0x13FE", "0x2FFE")]
    [InlineData("0x2FFE", "0x13FE")]
    public void No_rule_takes_a_confirmation_elsewhere_or_makes_one(string from, string to)
    {
        MigrationDevice Device(string at) => new MigrationDevice().Var(At(at).Index, U8, "0");

        DcfMigration migration = DcfMigration.Analyze(Device(from).Dcf((from, "0xA5")), Device(from).Eds(), Device(to).Eds(), [Rule(from, to)]);

        migration.Items.Should().ContainSingle().Which.Outcome.Should().Be(MigrationOutcome.ConfirmationDropped);
        Get(migration.Create(new DeviceDocumentService(), Undecided), to).Should().NotBe("0xA5");
    }

    [Fact]
    public void Without_a_confirmation_nothing_is_said_about_it()
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        dcf.Object(0x13FE).ParameterValue = null;
        next.Object(0x13FE).DefaultValue = "0";

        DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []).Items.Should().NotContain(i => i.Outcome == MigrationOutcome.ConfirmationDropped);
    }

    [Fact]
    public void A_signature_that_cannot_be_calculated_is_not_reported_as_calculated()
    {
        DeviceDocument next = SafetyDevice.Eds();
        next.Sub(0x1301, 2).DefaultValue = null;
        next.Sub(0x13FF, 1).DefaultValue = "0x0000";
        DcfMigration migration = DcfMigration.Analyze(SafetyDevice.Dcf(), SafetyDevice.Eds(), next, []);
        Dictionary<ParameterAddress, MigrationDecision> decisions = NewDefaults(migration);

        migration.Signatures(Undecided).Should().BeNull("a decision is open");
        MigratedSignature signature = migration.Signatures(decisions)!.Single(s => !s.IsCalculated);
        signature.Should().Match<MigratedSignature>(s => s.Value == "0x0000" && s.Address == "0x13FF:01 (0x1301:02)");
        migration.Create(new DeviceDocumentService(), decisions).Srdo(1).SignatureState.Should().Be(SrdoSignatureState.NotCalculable);

        Render(migration, Undecided).Should().Contain("## Signatures to be calculated anew").And.NotContain("cannot be calculated");
        Render(migration, decisions).Should().Contain("| Signature that cannot be calculated | 1 |").And.Contain("## Signatures that cannot be calculated").And.Contain("| 0x0000 | 0x1301:02 |");
        var file = new MigrationBatchFile(new ComparedDocument("a.dcf", null, DeviceDescriptionFormat.Dcf), migration, decisions);
        string batch = MigrationReportFormats.Render(new MigrationBatchReport(new ComparedDocument("b.eds", null, DeviceDescriptionFormat.Eds), null, [file], "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown);
        batch.Should().Contain("| Ready; signature cannot be calculated |").And.Contain("## Signatures that cannot be calculated");
    }

    // The value typed for the missing parameter makes it one that can be.
    [Fact]
    public void What_is_decided_makes_the_signature_calculable()
    {
        DeviceDocument next = SafetyDevice.Eds();
        next.Sub(0x1301, 2).DefaultValue = null;
        DcfMigration migration = DcfMigration.Analyze(SafetyDevice.Dcf(), SafetyDevice.Eds(), next, []);
        Dictionary<ParameterAddress, MigrationDecision> decisions = NewDefaults(migration);
        decisions[At("0x1301:02")] = new MigrationDecision(MigrationChoice.Other, "40");

        migration.Signatures(decisions).Should().NotBeEmpty().And.OnlyContain(s => s.IsCalculated && s.MissingValues.Count == 0);
    }

    // The signature of the new version is the one of its own defaults and of node-ID 1, not of what is taken over.
    [Fact]
    public void A_signature_only_the_new_version_has_is_calculated_for_what_was_taken_over()
    {
        DeviceDocument old = SafetyDevice.Eds(), dcf = SafetyDevice.Dcf();
        dcf.Sub(0x1301, 2).ParameterValue = "40";
        foreach (DeviceDocument document in new[] { old, dcf })
        {
            document.Object(0x13FF).SubObjects.Remove(1);
        }

        DcfMigration migration = DcfMigration.Analyze(dcf, old, SafetyDevice.Eds(), []);

        migration.Items.Single(i => i.Target == At("0x13FF:01")).Outcome.Should().Be(MigrationOutcome.Recalculated);
        Create(migration).Srdo(1).Should().Match<Srdo>(s => s.CycleTime!.Number == 40 && s.SignatureState == SrdoSignatureState.Matches);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(127)]
    public void A_configuration_made_from_an_EDS_has_the_signature_of_its_node(byte nodeId)
    {
        DeviceDocument sheet = SafetyDevice.Eds();
        sheet.Sub(0x1301, 5).DefaultValue = "0xFF+2*$NODEID";
        sheet.Sub(0x1301, 6).DefaultValue = "0x100+2*$NODEID";
        sheet.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.MatchesNodeId);

        DeviceDocument made = new DeviceDocumentService().CreateConfiguration(sheet, new DcfOptions(nodeId, 250));

        made.Srdo(1).Should().Match<Srdo>(s => s.SignatureState == SrdoSignatureState.Matches && s.PlainCobId!.Number == 0xFF + (2 * nodeId));
        sheet.Sub(0x13FF, 1).DefaultValue.Should().Be(SafetyDevice.Eds().Sub(0x13FF, 1).DefaultValue, "the EDS stays as it is");
    }

    [Fact]
    public void A_signature_that_is_wrong_in_the_EDS_stays_wrong()
    {
        DeviceDocument sheet = SafetyDevice.Eds();
        sheet.Sub(0x13FF, 1).DefaultValue = "0x1234";

        DeviceDocument made = new DeviceDocumentService().CreateConfiguration(sheet, new DcfOptions(3, 250));

        made.Srdo(1).Should().Match<Srdo>(s => s.SignatureState == SrdoSignatureState.Differs && s.StoredSignature!.Number == 0x1234);
    }

    // The new version can bring one itself: as a value, or as a formula that is evaluated for the node.
    [Theory]
    [InlineData("0xA5", "0")]
    [InlineData(null, "$NODEID+160")]
    public async Task No_confirmation_comes_from_the_new_version_either(string? value, string standard)
    {
        string directory = Directory.CreateTempSubdirectory("eds-confirmation-").FullName;
        try
        {
            var service = new DeviceDocumentService();
            DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
            dcf.Object(0x13FE).ParameterValue = "0xA5";
            (next.Object(0x13FE).ParameterValue, next.Object(0x13FE).DefaultValue) = (value, standard);
            DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []);

            Render(migration, NewDefaults(migration)).Should().MatchRegex(@"\| 0x13FE:00 \|.*Confirmation of the old parameters.*\| 0xA5 \|");
            foreach (DeviceDocument made in new[] { migration.Create(service, NewDefaults(migration)), service.CreateConfiguration(next, new DcfOptions(5, 250)) })
            {
                string path = Path.Join(directory, "made.dcf");
                await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
                CanOpenObject saved = (await service.OpenAsync(path, TestContext.Current.CancellationToken)).Object(0x13FE);
                (saved.ParameterValue, saved.DefaultValue).Should().Be((string.Empty, standard));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // It is a VAR by CiA 304, but an EDS can have it with sub-objects.
    [Fact]
    public void No_confirmation_comes_from_a_sub_object_either()
    {
        DeviceDocument next = SafetyDevice.Eds();
        next.Object(0x13FE).SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DataType = EdsDcfNet.CanOpenDataType.Unsigned8, DefaultValue = "0", ParameterValue = "0xA5" };

        CanOpenSubObject made = new DeviceDocumentService().CreateConfiguration(next, new DcfOptions(5, 250)).Sub(0x13FE, 1);

        (made.ParameterValue, made.DefaultValue).Should().Be((null, "0"));
    }

    // The signature of the new version is the one of node-ID 1; chosen for node 5 it has to be that of node 5.
    [Theory]
    [InlineData(MigrationChoice.NewDefault, SrdoSignatureState.Matches)]
    [InlineData(MigrationChoice.Keep, SrdoSignatureState.Differs)]
    [InlineData(MigrationChoice.Other, SrdoSignatureState.Differs)]
    public void The_signature_of_the_new_version_is_calculated_when_it_is_chosen(MigrationChoice choice, SrdoSignatureState expected)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), old = SafetyDevice.Eds(), next = SafetyDevice.Eds();
        old.Sub(0x13FF, 1).DefaultValue = "0x0000";
        (dcf.Sub(0x13FF, 1).DefaultValue, dcf.Sub(0x13FF, 1).ParameterValue) = ("0x0000", null);
        next.Sub(0x1301, 5).DefaultValue = "0xFF+2*$NODEID";
        next.Sub(0x1301, 6).DefaultValue = "0x100+2*$NODEID";
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);
        Item(migration, "0x13FF:01").Outcome.Should().Be(MigrationOutcome.DefaultChanged);
        Dictionary<ParameterAddress, MigrationDecision> decisions = NewDefaults(migration);
        decisions[At("0x13FF:01")] = new MigrationDecision(choice, choice == MigrationChoice.Other ? "0x5609" : null);

        migration.Signatures(Undecided).Should().BeNull();
        DeviceDocument made = migration.Create(new DeviceDocumentService(), decisions);

        made.Srdo(1).SignatureState.Should().Be(expected);
        string? stored = made.Srdo(1).StoredSignature!.Raw;
        MigratedSignature[] first = [.. migration.Signatures(decisions)!.Where(s => s.Item.Target == At("0x13FF:01"))];
        first.Select(s => (s.IsCalculated, s.Value)).Should().Equal(choice == MigrationChoice.NewDefault ? [(true, stored)] : []);
        Item(migration, "0x13FF:01").NewValue(decisions[At("0x13FF:01")]).Should().Be(choice == MigrationChoice.NewDefault ? null : stored);
        if (choice == MigrationChoice.NewDefault)
        {
            Render(migration, decisions).Should().Contain("## Signatures calculated anew").And.MatchRegex($@"\| new default \| {stored} \|");
            RenderBatch(migration, decisions).Should().MatchRegex($@"\| 0x13FF:01 \|.*\| new default \| {stored} \|");
            var open = new Dictionary<ParameterAddress, MigrationDecision> { [At("0x13FF:01")] = new(MigrationChoice.NewDefault) };
            foreach (string report in new[] { Render(migration, open), RenderBatch(migration, open) })
            {
                report.Should().Contain("| new default | to be calculated |").And.NotContain(stored);
            }
        }
    }

    // The report is about the decisions a row has, and not about the ones it was copied from.
    [Fact]
    public void A_row_copied_with_other_decisions_has_their_signatures()
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), old = SafetyDevice.Eds(), next = SafetyDevice.Eds();
        old.Sub(0x13FF, 1).DefaultValue = "0x0000";
        (dcf.Sub(0x13FF, 1).DefaultValue, dcf.Sub(0x13FF, 1).ParameterValue) = ("0x0000", null);
        DcfMigration migration = DcfMigration.Analyze(dcf, old, next, []);
        Dictionary<ParameterAddress, MigrationDecision> chosen = NewDefaults(migration);
        var kept = new Dictionary<ParameterAddress, MigrationDecision>(chosen) { [At("0x13FF:01")] = new(MigrationChoice.Keep) };
        string expected = RenderBatch(migration, chosen);
        expected.Should().MatchRegex(@"\| 0x13FF:01 \|.*\| new default \| 0x[0-9A-F]{4} \|");

        foreach (Dictionary<ParameterAddress, MigrationDecision> before in new[] { kept, Undecided })
        {
            RenderBatch(BatchFile(migration, before) with { Decisions = chosen }).Should().Be(expected);
        }
    }

    // A rule that replaces another value says nothing about this one; one that replaces it is an answer.
    [Theory]
    [InlineData("0x1234", null, null, MigrationOutcome.Recalculated, SrdoSignatureState.Matches)]
    [InlineData("0x1234", 1, null, MigrationOutcome.Recalculated, SrdoSignatureState.Matches)]
    [InlineData("0x1234", null, 0, MigrationOutcome.Recalculated, SrdoSignatureState.Matches)]
    [InlineData("0x1234", 1, 0, MigrationOutcome.Recalculated, SrdoSignatureState.Matches)]
    [InlineData("0x1234", null, 1, MigrationOutcome.DefaultChanged, SrdoSignatureState.Differs)]
    [InlineData("0x5609", null, null, MigrationOutcome.DefaultChanged, SrdoSignatureState.Differs)]
    [InlineData("0x5609", 1, 0, MigrationOutcome.DefaultChanged, SrdoSignatureState.Differs)]
    public void Only_a_rule_for_the_value_replaces_a_signature(string replaced, int? factor, int? offset, MigrationOutcome expected, SrdoSignatureState state)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        dcf.Sub(0x13FF, 1).ParameterValue = "0x5609";
        next.Sub(0x1301, 5).DefaultValue = "0xFF+2*$NODEID";
        next.Sub(0x1301, 6).DefaultValue = "0x100+2*$NODEID";
        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, [Rule("0x13FF:01", factor: factor, offset: offset, values: (replaced, "0x5678"))]);

        Item(migration, "0x13FF:01").Outcome.Should().Be(expected);
        Dictionary<ParameterAddress, MigrationDecision> decisions = NewDefaults(migration);
        if (decisions.ContainsKey(At("0x13FF:01")))
        {
            decisions[At("0x13FF:01")] = new MigrationDecision(MigrationChoice.Keep);
        }

        migration.Create(new DeviceDocumentService(), decisions).Srdo(1).SignatureState.Should().Be(state);
    }

    // Only the DCF states it, as its default.
    [Fact]
    public void A_right_signature_the_old_version_does_not_state_is_calculated()
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), old = SafetyDevice.Eds();
        (dcf.Sub(0x13FF, 1).DefaultValue, dcf.Sub(0x13FF, 1).ParameterValue) = ("0x5609", null);
        old.Sub(0x13FF, 1).DefaultValue = null;

        Item(DcfMigration.Analyze(dcf, old, SafetyDevice.Eds(), []), "0x13FF:01").Outcome.Should().Be(MigrationOutcome.Recalculated);
    }

    // A device whose confirmation is read-only there has lost it as well.
    [Theory]
    [InlineData(AccessType.ReadOnly, "0xA5", MigrationOutcome.ConfirmationDropped)]
    [InlineData(AccessType.Constant, "0xA5", MigrationOutcome.ConfirmationDropped)]
    [InlineData(AccessType.ReadOnly, "0", null)]
    [InlineData(AccessType.ReadOnly, null, null)]
    public void A_confirmation_is_lost_where_the_new_version_does_not_let_it_be_written(AccessType access, string? configured, MigrationOutcome? expected)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        dcf.Object(0x13FE).ParameterValue = configured;
        (next.Object(0x13FE).DefaultValue, next.Object(0x13FE).AccessType) = (configured, access);

        DcfMigration migration = DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []);

        migration.Items.Where(i => i.Source == At("0x13FE")).Select(i => (MigrationOutcome?)i.Outcome).Should().Equal(expected is null ? [] : [expected]);
        migration.Create(new DeviceDocumentService(), NewDefaults(migration)).Object(0x13FE).ParameterValue.Should().BeNullOrEmpty();
    }

    // A default both versions have, which was wrong in the old one and is right in the new one.
    [Theory]
    [InlineData(false, MigrationOutcome.Recalculated)]
    [InlineData(true, MigrationOutcome.Unchanged)]
    public void A_signature_nobody_configured_is_the_one_of_the_new_version(bool isConfigured, MigrationOutcome expected)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), old = SafetyDevice.Eds();
        string signature = old.Sub(0x13FF, 1).DefaultValue!;
        old.Sub(0x1301, 2).DefaultValue = "40";
        dcf.Sub(0x1301, 2).ParameterValue = "40";
        (dcf.Sub(0x13FF, 1).DefaultValue, dcf.Sub(0x13FF, 1).ParameterValue) = (signature, isConfigured ? signature : null);

        DcfMigration.Analyze(dcf, old, SafetyDevice.Eds(), []).Items.Single(i => i.Source == At("0x13FF:01")).Outcome.Should().Be(expected);
    }

    private static MigrationBatchFile BatchFile(DcfMigration migration, Dictionary<ParameterAddress, MigrationDecision> decisions)
        => new(new ComparedDocument("a.dcf", null, DeviceDescriptionFormat.Dcf), migration, decisions);

    private static string RenderBatch(DcfMigration migration, Dictionary<ParameterAddress, MigrationDecision> decisions) => RenderBatch(BatchFile(migration, decisions));

    private static string RenderBatch(MigrationBatchFile file)
        => MigrationReportFormats.Render(new MigrationBatchReport(new ComparedDocument("b.eds", null, DeviceDescriptionFormat.Eds), null, [file], "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown);

    private static string Render(DcfMigration migration, Dictionary<ParameterAddress, MigrationDecision> decisions)
        => MigrationReportFormats.Render(new MigrationReport(
            new ComparedDocument("a.dcf", null, DeviceDescriptionFormat.Dcf, false), null, new ComparedDocument("b.eds", null, DeviceDescriptionFormat.Eds, false), null, migration, decisions, "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown);

    [Theory]
    [InlineData("0xA5", "0xA5", MigrationOutcome.ConfirmationDropped)] // also where the new version starts with it
    [InlineData("0", "0xA5", MigrationOutcome.ConfirmationDropped)] // the other way round, it said that there is none
    [InlineData("0", "0x00", MigrationOutcome.Unchanged)]
    [InlineData(null, null, null)]
    public void A_configured_confirmation_is_lost_unless_there_was_none(string? configured, string? newDefault, MigrationOutcome? expected)
    {
        DeviceDocument dcf = SafetyDevice.Dcf(), next = SafetyDevice.Eds();
        dcf.Object(0x13FE).ParameterValue = configured;
        next.Object(0x13FE).DefaultValue = newDefault;

        DcfMigration.Analyze(dcf, SafetyDevice.Eds(), next, []).Items.Where(i => i.Source == At("0x13FE")).Select(i => i.Outcome)
            .Should().Equal(expected is { } outcome ? [outcome] : []);
    }

    [Fact]
    public void The_signature_of_an_SRDO_the_new_version_does_not_have_cannot_be_calculated()
    {
        DeviceDocument next = SafetyDevice.Eds();
        next.ObjectDictionary.Objects.Remove(0x1301);
        next.ObjectDictionary.Objects.Remove(0x1381);
        DcfMigration migration = DcfMigration.Analyze(SafetyDevice.Dcf(), SafetyDevice.Eds(), next, []);

        migration.Signatures(NewDefaults(migration))!.Single(s => !s.IsCalculated)
            .Should().Match<MigratedSignature>(s => s.MissingValues.Count == 0 && s.Address == "0x13FF:01");
        Render(migration, NewDefaults(migration)).Should().MatchRegex(@"\| 0x13FF:01 \|.*\| – \|\n");
    }

    // The validation time has no value for node 127.
    [Fact]
    public void A_signature_that_has_no_value_for_the_node_stays_and_does_not_match()
    {
        DeviceDocument sheet = SafetyDevice.Eds();
        sheet.Sub(0x1301, 3).DefaultValue = "$NODEID+200";
        var service = new DeviceDocumentService();
        string stored = $"0x{service.CreateConfiguration(sheet, new DcfOptions(1, 250)).Srdo(1).CalculatedSignature:X4}";
        sheet.Sub(0x13FF, 1).DefaultValue = stored;
        sheet.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.MatchesNodeId);

        DeviceDocument made = service.CreateConfiguration(sheet, new DcfOptions(127, 250));

        made.Srdo(1).Should().Match<Srdo>(s => s.SignatureState == SrdoSignatureState.NotCalculable && s.StoredSignature!.Raw == stored);
    }
}
