using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Migration;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Migration;

public sealed class DcfMigrationTests
{
    private static readonly Dictionary<ParameterAddress, MigrationDecision> NothingDecided = [];

    private static DcfMigration Analyze(MigrationDevice old, MigrationDevice next, (string, string)[] values, params MigrationRule[] rules)
        => DcfMigration.Analyze(old.Dcf(values), old.Eds(), next.Eds("next.eds"), rules);

    // One object 0x2000 in both versions, with a value or without.
    private static MigrationItem? Single(MigrationDevice old, MigrationDevice next, string? value, MigrationRule? rule = null)
        => Analyze(old, next, value is null ? [] : [("0x2000", value)], rule is null ? [] : [rule]).Items.SingleOrDefault(i => i.Source == At("0x2000"));

    [Theory]
    [InlineData("7", "5", "5", MigrationOutcome.Unchanged)] // configured
    [InlineData(null, "5", "5", MigrationOutcome.Unchanged)]
    [InlineData(null, "5", "0x05", MigrationOutcome.Unchanged)] // the same number
    [InlineData("7", "5", "6", MigrationOutcome.Unchanged)] // chosen on purpose, whatever the default is
    [InlineData("6", "5", "6", MigrationOutcome.Unchanged)]
    [InlineData("5", "5", "6", MigrationOutcome.DefaultChanged)] // on purpose or not: nobody can tell
    [InlineData("0x5", "5", "6", MigrationOutcome.DefaultChanged)]
    [InlineData(null, "5", "6", MigrationOutcome.DefaultChanged)]
    [InlineData(null, "5", null, MigrationOutcome.DefaultChanged)]
    [InlineData(null, null, "6", MigrationOutcome.Unchanged)]
    [InlineData("$NODEID+0x180", "$NODEID+0x180", "$NODEID+0x200", MigrationOutcome.DefaultChanged)]
    [InlineData("0x185", "$NODEID+0x180", "$NODEID+0x180", MigrationOutcome.Unchanged)]
    [InlineData("0x186", "$NODEID+0x180", "$NODEID+0x200", MigrationOutcome.Unchanged)]
    public void A_value_is_taken_over_unless_it_is_a_default_that_changed(string? value, string? oldDefault, string? newDefault, MigrationOutcome expected)
    {
        MigrationItem item = Single(new MigrationDevice().Var(0x2000, U16, oldDefault), new MigrationDevice().Var(0x2000, U16, newDefault), value)!;

        item.Outcome.Should().Be(expected);
        item.NeedsDecision.Should().Be(expected == MigrationOutcome.DefaultChanged);
    }

    [Fact]
    public void An_object_without_any_value_is_not_listed()
        => Single(new MigrationDevice().Var(0x2000, U16, null), new MigrationDevice().Var(0x2000, U16, null), null).Should().BeNull();

    [Theory]
    [InlineData(U16, "100", U32, "100", "100", true)]
    [InlineData(U16, "0x64", U8, "100", "0x64", true)]
    [InlineData(U16, "1000", U8, "0", "1000", false)]
    [InlineData(I8, "0xFF", I16, "0", "0xFFFF", true)] // -1 in both
    [InlineData(I8, "-1", U8, "0", "-1", false)]
    [InlineData(I8, "0xFF", U8, "0", "-1", false)]
    [InlineData(U16, "0x10", Real, "0", "16", true)] // hexadecimal would be a bit pattern
    [InlineData(Real, "2.5", U16, "0", "2.5", false)]
    [InlineData(U16, "$NODEID+0x180", U8, "0", "$NODEID+0x180", false)]
    [InlineData(U16, "$NODEID+0x180", U32, "0", "$NODEID+0x180", true)]
    [InlineData(U16, "$NODEID+0x180", Text, "0", "$NODEID+0x180", true)]
    public void Another_data_type_is_a_decision(ushort oldType, string value, ushort newType, string newDefault, string kept, bool canKeep)
    {
        MigrationItem item = Single(new MigrationDevice().Var(0x2000, oldType, "1"), new MigrationDevice().Var(0x2000, newType, newDefault), value)!;

        (item.Kept, item.CanKeep).Should().Be((kept, canKeep));

        // Where the value is what the new version starts with anyway, there is nothing to choose.
        item.Outcome.Should().Be(kept is "100" or "0x64" ? MigrationOutcome.Unchanged : MigrationOutcome.DataTypeChanged);
    }

    [Theory]
    [InlineData("500", MigrationOutcome.Unchanged)]
    [InlineData("501", MigrationOutcome.OutOfRange)]
    public void A_value_outside_the_new_limits_is_a_decision(string value, MigrationOutcome expected)
    {
        MigrationItem item = Single(new MigrationDevice().Var(0x2000, U16, "1", high: "1000"), new MigrationDevice().Var(0x2000, U16, "1", high: "500"), value)!;

        item.Outcome.Should().Be(expected);
        item.CanKeep.Should().BeTrue("limits warn, they do not forbid");
        item.Range.Should().Be(expected == MigrationOutcome.OutOfRange ? "0\u00A0…\u00A0500" : null);
    }

    [Theory]
    [InlineData("7", AccessType.ReadWrite, "1", MigrationOutcome.ReadOnly)]
    [InlineData("7", AccessType.ReadWrite, "7", null)] // the device has that value anyway
    [InlineData(null, AccessType.ReadWrite, "2", null)] // nobody set it
    [InlineData("1", AccessType.ReadOnly, "2", null)] // such as a revision number
    [InlineData("7", AccessType.ReadOnly, "2", MigrationOutcome.ReadOnly)]
    public void A_configured_value_the_new_version_does_not_take_is_named(string? value, AccessType access, string newDefault, MigrationOutcome? expected)
        => Single(new MigrationDevice().Var(0x2000, U16, "1", access), new MigrationDevice().Var(0x2000, U16, newDefault, AccessType.Constant), value)?.Outcome.Should().Be(expected);

    [Fact]
    public void Objects_that_come_and_go_are_named_when_they_are_parameters()
    {
        MigrationDevice old = new MigrationDevice().Var(0x0040, U8, "1").Var(0x2000, U16, "1").Var(0x2001, U16, "1", AccessType.ReadOnly).Var(0x2002, U16, "1", AccessType.ReadOnly);
        MigrationDevice next = new MigrationDevice().Var(0x3000, U16, "9").Var(0x3001, U16, "1", AccessType.ReadOnly).Var(0x2002, U16, "2");

        Analyze(old, next, []).Items.Select(i => (i.Outcome, i.Source, i.Target, i.OldValue, i.NewDefault)).Should().Equal(
            (MigrationOutcome.Removed, At("0x2000"), null, "1", null),
            (MigrationOutcome.New, At("0x2002"), At("0x2002"), null, "2"),
            (MigrationOutcome.New, null, At("0x3000"), null, "9"));
    }

    [Fact]
    public void An_object_that_got_sub_objects_is_another_one()
    {
        MigrationDevice next = new MigrationDevice().Record(0x2000, (0, U8, "1", AccessType.ReadOnly), (1, U16, "1", AccessType.ReadWrite));

        Analyze(new MigrationDevice().Var(0x2000, U16, "1"), next, [("0x2000", "7")]).Items.Select(i => (i.Outcome, i.Name)).Should().Equal(
            (MigrationOutcome.Removed, "P2000"), (MigrationOutcome.New, "P2000 / S1"));

        // A rule can say that it is the same after all.
        Analyze(new MigrationDevice().Var(0x2000, U16, "1"), next, [("0x2000", "7")], Rule("0x2000", "0x2000:01")).Items
            .Select(i => (i.Outcome, i.Target, i.Kept)).Should().Equal((MigrationOutcome.ByRule, At("0x2000:01"), "7"));
    }

    [Theory]
    [InlineData(U16, "25", 10.0, null, U16, "250")]
    [InlineData(U16, "0x19", 10.0, null, U16, "0xFA")]
    [InlineData(U16, "25", null, -5.0, U16, "20")]
    [InlineData(U16, "25", 0.1, null, Real, "2.5")]
    [InlineData(Real, "2.5", 10.0, 1.0, U16, "26")]
    [InlineData(Real, "0.3", 0.1, null, Real, "0.03")]
    [InlineData(U16, "25", 0.1, null, U16, null)] // no whole number
    [InlineData(Text, "abc", 2.0, null, U16, null)]
    [InlineData(CanOpenDataType.Unsigned64, "0x4000000000000000", 79228162514264337593543950335.0, null, U16, null)]
    public void A_rule_converts_a_value(ushort oldType, string value, double? factor, double? offset, ushort newType, string? expected)
    {
        decimal? by = factor is { } f ? (f > 1e20 ? decimal.MaxValue : (decimal)f) : null;

        MigrationItem item = Single(new MigrationDevice().Var(0x2000, oldType, null), new MigrationDevice().Var(0x2000, newType, "1"), value, Rule("0x2000", factor: by, offset: (decimal?)offset))!;

        (item.Outcome, item.Kept).Should().Be((expected is null ? MigrationOutcome.RuleFailed : MigrationOutcome.ByRule, expected));
        item.CanKeep.Should().Be(expected is not null);
    }

    [Fact]
    public void A_result_the_data_type_cannot_hold_is_a_decision()
    {
        MigrationItem item = Single(new MigrationDevice().Var(0x2000, U16, "1"), new MigrationDevice().Var(0x2000, U8, "1"), "0x64", Rule("0x2000", factor: 10))!;

        (item.Outcome, item.Kept, item.CanKeep).Should().Be((MigrationOutcome.DataTypeChanged, "1000", false));
    }

    [Fact]
    public void A_rule_converts_the_old_default_too_before_it_is_compared()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "100"), same = new MigrationDevice().Var(0x2000, U16, "1000"), other = new MigrationDevice().Var(0x2000, U16, "2000");

        Single(old, same, null, Rule("0x2000", factor: 10))!.Outcome.Should().Be(MigrationOutcome.ByRule);
        Single(old, other, "100", Rule("0x2000", factor: 10))!.Outcome.Should().Be(MigrationOutcome.DefaultChanged);
    }

    [Theory]
    [InlineData("3", "5", MigrationOutcome.ByRule)]
    [InlineData("0x3", "5", MigrationOutcome.ByRule)]
    [InlineData("4", "4", MigrationOutcome.Unchanged)]
    public void A_rule_replaces_the_values_it_names(string value, string expected, MigrationOutcome outcome)
        => Single(new MigrationDevice().Var(0x2000, U8, "0"), new MigrationDevice().Var(0x2000, U8, "0"), value, Rule("0x2000", values: ("3", " 5 ")))!
            .Should().Match<MigrationItem>(i => i.Outcome == outcome && i.Kept == expected);

    [Fact]
    public void A_moved_object_takes_its_place_and_the_one_that_was_there_is_gone()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "1").Var(0x2001, U16, "1");
        MigrationDevice next = new MigrationDevice().Var(0x2000, U16, "3").Var(0x2001, U16, "1");

        Analyze(old, next, [("0x2000", "7"), ("0x2001", "8")], Rule("0x2000", "0x2001")).Items.Select(i => (i.Outcome, i.Source, i.Target, i.Kept)).Should().Equal(
            (MigrationOutcome.ByRule, At("0x2000"), At("0x2001"), "7"),
            (MigrationOutcome.New, null, At("0x2000"), null),
            (MigrationOutcome.Removed, At("0x2001"), null, null));
    }

    private static MigrationDevice Mapped(ushort mapped, ushort type, params string[] mapping)
        => new MigrationDevice().Var(mapped, type, "0", mappable: true).Var(0x2050, U16, "0", mappable: true).Var(0x2051, U16, "0").Mapping(0x1A00, mapping);

    [Fact]
    public void A_mapping_entry_follows_an_object_a_rule_moved()
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x00050008"), next = Mapped(0x2010, U16, "0x20100010", "0x00050008");
        MigrationRule rule = Rule("0x2000", "0x2010");

        Analyze(old, next, [], rule).Items.Single(i => i.Source == At("0x1A00:01")).Should()
            .Match<MigrationItem>(i => i.Outcome == MigrationOutcome.ByRule && i.Kept == "0x20100010");
        Analyze(old, next, [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20000010")], rule).Items.Where(i => i.Source?.Index == 0x1A00).Select(i => (i.Outcome, i.Kept)).Should().Equal(
            (MigrationOutcome.Unchanged, "2"), (MigrationOutcome.Unchanged, "0x20500010"), (MigrationOutcome.ByRule, "0x20100010"));
    }

    [Theory]
    [InlineData("0x20000010")] // gone
    [InlineData("0x20510010")] // not mappable
    [InlineData("0x20500008")] // another length
    public void A_mapping_entry_that_names_nothing_to_map_is_a_decision(string entry)
        => Analyze(Mapped(0x2000, U16, "0x20500010"), Mapped(0x2010, U16, "0x20500010"), [("0x1A00:01", entry)]).Items.Single(i => i.Source == At("0x1A00:01"))
            .Outcome.Should().Be(MigrationOutcome.MappingBroken);

    [Fact]
    public void A_default_mapping_that_changed_is_one_decision()
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x20500010"), next = Mapped(0x2000, U16, "0x20500010", "0x20000010");

        DcfMigration migration = Analyze(old, next, []);
        MigrationItem[] entries = [.. migration.Items.Where(i => i.Outcome == MigrationOutcome.DefaultChanged)];
        entries.Select(i => i.Source).Should().Equal(At("0x1A00:01"), At("0x1A00:02"));
        migration.DecidedWith(entries[0]).Should().Equal(entries);
        migration.DecidedWith(migration.Items[^1]).Should().Equal(migration.Items[^1]);

        // One entry of somebody's own makes the whole mapping theirs.
        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Should().NotContain(i => i.NeedsDecision);
    }

    [Fact]
    public void Without_the_old_EDS_the_defaults_in_the_DCF_count()
    {
        DeviceDocument dcf = new MigrationDevice().Var(0x2000, U16, "5").Var(0x2001, U16, "5").Dcf(("0x2000", "5"), ("0x2001", "7"));
        DeviceDocument next = new MigrationDevice().Var(0x2000, U16, "6").Var(0x2001, U16, "6").Eds();

        DcfMigration migration = DcfMigration.Analyze(dcf, null, next, []);

        migration.Items.Select(i => i.Outcome).Should().Equal(MigrationOutcome.DefaultChanged, MigrationOutcome.Unchanged);
        migration.Notes.Should().Equal(new MigrationNote(MigrationNoteKind.NoOldDataSheet));
    }

    [Fact]
    public void An_object_only_the_DCF_has_is_compared_with_its_own_default()
    {
        DeviceDocument dcf = new MigrationDevice().Var(0x2000, U16, "5").Dcf(("0x2000", "5"));

        DcfMigration.Analyze(dcf, new MigrationDevice().Eds(), new MigrationDevice().Var(0x2000, U16, "6").Eds(), [])
            .Items.Single().Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.DefaultChanged && i.OldDefault == "5");
    }

    [Fact]
    public void Notes_name_what_does_not_fit_together()
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, U16, "5"), next = new MigrationDevice().Var(0x2000, U16, "5");
        (device.Sheet.DeviceInfo.VendorNumber, device.Sheet.DeviceInfo.ProductNumber) = (1, 2);
        DeviceDocument dcf = device.Dcf();
        dcf.Configuration!.ConnectedModules.Add(1);
        device.Sheet.DeviceInfo.VendorNumber = 9;
        (next.Sheet.DeviceInfo.VendorNumber, next.Sheet.DeviceInfo.ProductNumber) = (0, 3);
        next.Sheet.DeviceInfo.SupportedBaudRates.BaudRate500 = true;

        DcfMigration.Analyze(dcf, device.Eds(), next.Eds(), [Rule("0x2001", factor: 2), Rule("0x2000", "0x2002")]).Notes.Should().Equal(
            new MigrationNote(MigrationNoteKind.OldOfOtherDevice),
            new MigrationNote(MigrationNoteKind.NewOfOtherDevice),
            new MigrationNote(MigrationNoteKind.BitRateNotSupported, "250"),
            new MigrationNote(MigrationNoteKind.ModulesDropped),
            new MigrationNote(MigrationNoteKind.RuleWithoutTarget, "0x2002:00"),
            new MigrationNote(MigrationNoteKind.RuleWithoutSource, "0x2001:00"));
    }

    [Fact]
    public void Only_a_DCF_with_a_node_ID_and_EDS_files_can_be_migrated()
    {
        MigrationDevice device = new();
        DeviceDocument dcf = device.Dcf(), nameless = device.Dcf();
        nameless.Commissioning!.NodeId = 0;
        DeviceDocument xdd = DeviceDocument.ForNewDataSheet("d.xdd", device.Sheet, DeviceDescriptionFormat.Xdd);

        ((Action)(() => DcfMigration.Analyze(device.Eds(), null, device.Eds(), []))).Should().Throw<ArgumentException>();
        ((Action)(() => DcfMigration.Analyze(nameless, null, device.Eds(), []))).Should().Throw<ArgumentException>();
        ((Action)(() => DcfMigration.Analyze(dcf, null, xdd, []))).Should().Throw<ArgumentException>();
        ((Action)(() => DcfMigration.Analyze(dcf, xdd, device.Eds(), []))).Should().Throw<ArgumentException>();
        DcfMigration.HasNodeId(device.Eds()).Should().BeFalse();
    }

    [Fact]
    public async Task The_new_DCF_has_the_values_taken_over_and_decided()
    {
        MigrationDevice old = new MigrationDevice(), next = new MigrationDevice();
        foreach (ushort index in new ushort[] { 0x2000, 0x2001, 0x2002, 0x2003, 0x2004 })
        {
            old.Var(index, U16, "5");
            next.Var(index, U16, index < 0x2002 ? "5" : "6");
        }

        old.Var(0x2005, U16, "5").Record(0x2100, (0, U8, "1", AccessType.ReadOnly), (1, U16, "5", AccessType.ReadWrite));
        next.Var(0x2006, U16, "9").Var(0x1014, U32, "$NODEID+0x80").Record(0x2200, (0, U8, "3", AccessType.ReadOnly), (3, U16, "50", AccessType.ReadWrite));
        DcfMigration migration = Analyze(old, next, [("0x2000", "7"), ("0x2005", "8"), ("0x2100:01", "0x0A")], Rule("0x2100:01", "0x2200:03", 10));
        var decisions = new Dictionary<ParameterAddress, MigrationDecision>
        {
            [At("0x2002")] = new(MigrationChoice.Keep),
            [At("0x2003")] = new(MigrationChoice.NewDefault),
            [At("0x2004")] = new(MigrationChoice.Other, "11"),
        };
        var service = new DeviceDocumentService();

        DeviceDocument made = migration.Create(service, decisions);

        made.IsNew.Should().BeTrue();
        (made.FileName, made.FileInfo.FileName, made.FileInfo.LastEds).Should().Be(("machine-migrated.dcf", "machine-migrated.dcf", string.Empty));

        // As it is read from the file that a save writes.
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument read = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            read.Commissioning!.Should().BeEquivalentTo(new { NodeId = 5, Baudrate = 250, NodeName = "Valve" });
            new[] { "0x2000", "0x2001", "0x2002", "0x2003", "0x2004", "0x2006", "0x1014", "0x2200:03" }.Select(a => Get(read, a))
                .Should().Equal("7", "", "5", "", "11", "", "0x85", "0x64");
            read.ObjectDictionary.Objects.Should().NotContainKey(0x2005);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Nothing_is_made_while_a_decision_is_missing_or_impossible()
    {
        DcfMigration migration = Analyze(new MigrationDevice().Var(0x2000, U16, "5"), new MigrationDevice().Var(0x2000, U8, "6"), [("0x2000", "1000")]);
        var service = new DeviceDocumentService();

        ((Action)(() => migration.Create(service, NothingDecided))).Should().Throw<InvalidOperationException>();
        ((Action)(() => migration.Create(service, new Dictionary<ParameterAddress, MigrationDecision> { [At("0x2000")] = new(MigrationChoice.Keep) }))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void What_only_a_configuration_has_goes_along()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "5").Var(0x2001, U16, "5").Record(0x2100, (1, U16, "5", AccessType.ReadWrite), (2, U16, "5", AccessType.ReadWrite));
        MigrationDevice next = new MigrationDevice().Var(0x2010, U16, "5").Record(0x2100, (1, U16, "5", AccessType.ReadWrite));
        old.Sheet.AdditionalSections["Old"] = new() { ["A"] = "1" };
        old.Sheet.AdditionalSections["Both"] = new() { ["A"] = "1" };
        next.Sheet.AdditionalSections["Both"] = new() { ["A"] = "2" };
        next.Sheet.SupportedModules.Add(new ModuleInfo { ModuleNumber = 1, ProductName = "Module" });
        DeviceDocument dcf = old.Dcf();
        DeviceConfigurationFile configuration = dcf.Configuration!;
        configuration.AdditionalSections["Own"] = new() { ["B"] = "3" };
        configuration.ConnectedModules.Add(1);
        configuration.Comments = new Comments { Lines = 1 };
        configuration.Comments.CommentLines[1] = "Set by hand";
        configuration.DeviceCommissioning.Baudrate = 33;
        configuration.DeviceCommissioning.LssSerialNumber = 4711;
        configuration.DeviceCommissioning.RemainingEntries["Extra"] = "x";
        (configuration.ObjectDictionary.Objects[0x2000].Denotation, configuration.ObjectDictionary.Objects[0x2000].UploadFile) = ("Pressure", "up.bin");
        (configuration.ObjectDictionary.Objects[0x2001].Denotation, configuration.ObjectDictionary.Objects[0x2100].Denotation) = ("Gone", "Whole");
        configuration.ObjectDictionary.Objects[0x2100].SubObjects[1].Denotation = "Part";

        DeviceConfigurationFile made = DcfMigration.Analyze(dcf, old.Eds(), next.Eds(), [Rule("0x2000", "0x2010")]).Create(new DeviceDocumentService(), NothingDecided).Configuration!;

        made.AdditionalSections.Select(s => (s.Key, s.Value.Values.Single())).Should().BeEquivalentTo([("Both", "2"), ("Own", "3")]);
        made.ConnectedModules.Should().Equal(1);
        made.Comments!.CommentLines.Values.Should().Equal("Set by hand");
        made.Comments.Should().NotBeSameAs(configuration.Comments);
        (made.DeviceCommissioning.Baudrate, made.DeviceCommissioning.LssSerialNumber, made.DeviceCommissioning.RemainingEntries["Extra"]).Should().Be(((ushort)33, 4711u, "x"));
        CanOpenObject moved = made.ObjectDictionary.Objects[0x2010], record = made.ObjectDictionary.Objects[0x2100];
        (moved.Denotation, moved.UploadFile, record.Denotation, record.SubObjects[1].Denotation).Should().Be(("Pressure", "up.bin", "Whole", "Part"));
    }

    [Theory]
    [InlineData("0x2200:01", "0x2200:02", null, "Whole", null)] // moved with all it has
    [InlineData("0x2200:01", null, "Whole", null, null)] // one entry stays
    [InlineData("0x2200:01", "0x2300:02", null, null, null)] // torn apart
    [InlineData("0x2300:01", "0x2300:02", null, null, "Whole")] // moved to where another was
    public void The_keys_of_a_record_go_where_its_entries_go(string first, string? second, string? at2100, string? at2200, string? at2300)
    {
        MigrationDevice Version(params ushort[] records) => records.Aggregate(new MigrationDevice(), (d, r) => d.Record(r, (0, U8, "2", AccessType.ReadOnly), (1, U16, "1", AccessType.ReadWrite), (2, U16, "1", AccessType.ReadWrite)));
        MigrationDevice old = Version(0x2100);
        DeviceDocument dcf = old.Dcf();
        dcf.ObjectDictionary.Objects[0x2100].Denotation = "Whole";

        MigrationRule[] rules = [Rule("0x2100:01", first), .. second is null ? Array.Empty<MigrationRule>() : [Rule("0x2100:02", second)]];
        Dictionary<ushort, CanOpenObject> made = DcfMigration.Analyze(dcf, old.Eds(), Version(0x2100, 0x2200, 0x2300).Eds(), rules)
            .Create(new DeviceDocumentService(), NothingDecided).ObjectDictionary.Objects;

        new[] { made[0x2100].Denotation, made[0x2200].Denotation, made[0x2300].Denotation }.Select(d => string.IsNullOrEmpty(d) ? null : d).Should().Equal(at2100, at2200, at2300);
    }

    [Fact]
    public void A_broken_entry_is_decided_with_the_rest_of_a_mapping_that_follows_the_default()
    {
        DcfMigration migration = Analyze(Mapped(0x2000, U16, "0x20000010", "0x20500010"), Mapped(0x2010, U16, "0x20500010", "0x20100010"), []);
        MigrationItem[] entries = [.. migration.Items.Where(i => i.NeedsDecision)];
        DeviceDocument Create(MigrationChoice second) => migration.Create(new DeviceDocumentService(), new Dictionary<ParameterAddress, MigrationDecision>
        {
            [At("0x1A00:01")] = new(MigrationChoice.NewDefault),
            [At("0x1A00:02")] = new(second),
        });

        entries.Select(i => (i.Outcome, i.Mapping)).Should().Equal((MigrationOutcome.MappingBroken, (ushort?)0x1A00), (MigrationOutcome.DefaultChanged, (ushort?)0x1A00));
        migration.DecidedWith(entries[0]).Should().Equal(entries);
        ((Action)(() => Create(MigrationChoice.Keep))).Should().Throw<InvalidOperationException>().WithMessage("*differently*");
        Get(Create(MigrationChoice.NewDefault), "0x1A00:02").Should().BeNull("the default is not written as a configured value");
    }

    [Theory]
    [InlineData(false, "Moved")]
    [InlineData(true, "There before")]
    public void A_record_that_moves_in_brings_its_keys_unless_one_is_there(bool stays, string expected)
    {
        MigrationDevice Records(params (ushort Index, byte[] Subs)[] records) => records.Aggregate(new MigrationDevice(), (d, r) => d.Record(
            r.Index, [(0, U8, "2", AccessType.ReadOnly), .. r.Subs.Select(s => (s, U16, "1", AccessType.ReadWrite))]));
        MigrationDevice old = Records((0x2300, [1]), (0x2200, [1])), next = Records((0x2200, stays ? [1, 2] : [2]));
        DeviceDocument dcf = old.Dcf();
        (dcf.ObjectDictionary.Objects[0x2300].Denotation, dcf.ObjectDictionary.Objects[0x2200].Denotation) = ("Moved", "There before");

        DcfMigration.Analyze(dcf, old.Eds(), next.Eds(), [Rule("0x2300:01", "0x2200:02")]).Create(new DeviceDocumentService(), NothingDecided)
            .ObjectDictionary.Objects[0x2200].Denotation.Should().Be(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // sub-index FFh describes the record
    public void A_record_with_nothing_but_the_number_of_entries_keeps_its_keys(bool isDescribed)
    {
        (byte, ushort, string?, AccessType) count = (0, U8, "0", AccessType.ReadWrite), description = (0xFF, U32, "0x0509", AccessType.Constant);
        MigrationDevice device = new MigrationDevice().Record(0x1A00, isDescribed ? [count, description] : [count]);
        DeviceDocument dcf = device.Dcf();
        dcf.ObjectDictionary.Objects[0x1A00].Denotation = "Unused";

        DcfMigration.Analyze(dcf, device.Eds(), device.Eds(), []).Create(new DeviceDocumentService(), NothingDecided)
            .ObjectDictionary.Objects[0x1A00].Denotation.Should().Be("Unused");
    }

    [Fact]
    public void A_mapping_with_an_entry_that_cannot_be_kept_can_only_be_replaced()
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x20500010"), next = Mapped(0x2000, U16, "0x20500010", "0x20000010");
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[1].DataType = U8;

        DcfMigration migration = Analyze(old, next, []);
        MigrationItem[] entries = [.. migration.Items.Where(i => i.NeedsDecision)];

        entries.Select(i => (i.Outcome, i.CanKeep, i.Mapping)).Should().Equal(
            (MigrationOutcome.DataTypeChanged, false, (ushort?)0x1A00), (MigrationOutcome.DefaultChanged, false, (ushort?)0x1A00));
        migration.DecidedWith(entries[0]).Should().Equal(entries);
    }

    [Fact]
    public void Comments_the_old_version_had_are_not_taken_along()
    {
        MigrationDevice old = new();
        old.Sheet.Comments = new Comments { Lines = 1 };
        old.Sheet.Comments.CommentLines[1] = "Version 1";

        DcfMigration.Analyze(old.Dcf(), old.Eds(), new MigrationDevice().Eds(), []).Create(new DeviceDocumentService(), NothingDecided)
            .Comments?.CommentLines.Should().BeNullOrEmpty();
    }

    // The example files the other tests use as well.
    [Fact]
    public async Task A_configuration_goes_to_the_very_version_it_was_made_from_without_a_question()
    {
        var service = new DeviceDocumentService();
        DeviceDocument eds = await service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken), dcf = await service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);

        DcfMigration migration = DcfMigration.Analyze(dcf, eds, eds, []);
        DeviceDocument made = migration.Create(service, NothingDecided);

        migration.Items.Should().NotBeEmpty().And.OnlyContain(i => i.Outcome == MigrationOutcome.Unchanged);
        migration.Notes.Should().BeEmpty();
        made.FileInfo.LastEds.Should().Be("sample-device.eds");
        Get(made, "0x1017").Should().Be("500");
    }

    [Theory]
    [InlineData("valve-1.0.eds", true)]
    [InlineData("C:\\Projects\\valve-1.0.eds", true)]
    [InlineData("/home/me/valve-1.0.eds ", true)]
    [InlineData("gone.eds", false)]
    [InlineData("machine-4711.dcf", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task The_old_EDS_is_found_beside_the_DCF_by_its_name(string? lastEds, bool isFound)
    {
        DeviceDocument dcf = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf("machine-4711.dcf"), TestContext.Current.CancellationToken);
        dcf.FileInfo.LastEds = lastEds!;

        DcfMigration.FindOldSheet(dcf).Should().Be(isFound ? TestFiles.PathOf("valve-1.0.eds") : null);
    }

    [Fact]
    public void A_DCF_that_was_never_saved_has_no_folder_to_look_in()
    {
        DeviceDocument dcf = new MigrationDevice().Var(0x2000, MigrationDevice.U8, "1").Dcf();
        dcf.FileInfo.LastEds = "valve-1.0.eds";

        DcfMigration.FindOldSheet(dcf).Should().BeNull();
    }

    [Fact]
    public void What_is_read_only_now_keeps_the_new_default()
    {
        DcfMigration migration = Analyze(new MigrationDevice().Var(0x2000, U16, "1"), new MigrationDevice().Var(0x2000, U16, "2", AccessType.ReadOnly), [("0x2000", "7")]);

        migration.Items.Single().Outcome.Should().Be(MigrationOutcome.ReadOnly);
        Get(migration.Create(new DeviceDocumentService(), NothingDecided), "0x2000").Should().NotBe("7");
    }

    [Fact]
    public void An_own_mapping_is_written_as_a_whole()
    {
        MigrationDevice Version(string second) => new MigrationDevice().Var(0x2000, U16, "1", mappable: true).Var(0x2001, U16, "1", mappable: true).Mapping(0x1A00, "0x20000010", second);
        DcfMigration migration = Analyze(Version("0x20010010"), Version("0x20000010"), [("0x1A00:01", "0x20010010")]);

        DeviceDocument made = migration.Create(new DeviceDocumentService(), NothingDecided);

        // The second entry is not configured: it was the default of the old version.
        (Get(made, "0x1A00:01"), Get(made, "0x1A00:02")).Should().Be(("0x20010010", "0x20010010"));
    }

    [Fact]
    public void A_mapping_entry_that_names_no_object_stays()
    {
        MigrationDevice Version() => new MigrationDevice().Var(0x2000, Text, "a", mappable: true).Mapping(0x1600, "0", "0", "0");

        IEnumerable<MigrationItem> Entries(string second) => Analyze(Version(), Version(), [("0x1600:01", "0x00050008"), ("0x1600:02", second), ("0x1600:03", "0x20000040")])
            .Items.Where(i => i.IsConfigured && i.Source!.Value.Index == 0x1600);

        Entries("0x00060010").Should().HaveCount(3).And.OnlyContain(i => i.Outcome == MigrationOutcome.Unchanged);

        // What is no mapping entry at all makes the mapping a question.
        Entries("none").Should().HaveCount(3).And.OnlyContain(i => i.NeedsDecision);
    }

    [Theory]
    [InlineData(U16, "7", null, "7", true)]
    [InlineData(null, "7", U16, "7", true)]
    [InlineData(U16, "300", U8, "300", false)]
    [InlineData(U16, "0x10", U32, "0x10", true)]
    [InlineData(U16, "$NODEID+1", U32, "$NODEID+1", true)]
    [InlineData(Real, "1.5", U16, "1.5", false)]
    [InlineData(U16, "7", Real, "7", true)]
    [InlineData(U16, "abc", U32, "abc", false)]
    public void A_value_is_written_for_another_data_type(ushort? from, string value, ushort? to, string kept, bool canKeep)
    {
        MigrationItem item = Single(new MigrationDevice().Var(0x2000, from, "1"), new MigrationDevice().Var(0x2000, to, "1"), value)!;

        (item.Outcome, item.Kept, item.CanKeep).Should().Be((MigrationOutcome.DataTypeChanged, kept, canKeep));
    }

    [Theory]
    [InlineData("9999999999999999999999999999999999999999")]
    [InlineData("abc")]
    public void What_is_no_number_of_the_type_cannot_be_converted(string value)
        => Single(new MigrationDevice().Var(0x2000, CanOpenDataType.Unsigned64, "1"), new MigrationDevice().Var(0x2000, CanOpenDataType.Unsigned64, "1"),
            value, Rule("0x2000", factor: 2))!.Outcome.Should().Be(MigrationOutcome.RuleFailed);

    [Fact]
    public void An_old_EDS_that_has_another_kind_of_object_does_not_say_the_default()
    {
        MigrationDevice dcf = new MigrationDevice().Var(0x2000, U16, "5"), old = new MigrationDevice().Record(0x2000, (0, U16, "6", AccessType.ReadWrite));

        DcfMigration.Analyze(dcf.Dcf(), old.Eds(), dcf.Eds(), []).Items.Single(i => i.Source == At("0x2000")).OldDefault.Should().Be("5");
    }

    [Fact]
    public void Without_the_old_EDS_all_sections_and_comments_go_along()
    {
        MigrationDevice device = new();
        DeviceDocument dcf = device.Dcf();
        dcf.Configuration!.AdditionalSections["Own"] = new() { ["B"] = "3" };
        dcf.Configuration.Comments = new Comments { Lines = 1 };
        dcf.Configuration.Comments.CommentLines[1] = "Set by hand";
        dcf.Configuration.ConnectedModules.Add(1);

        DeviceConfigurationFile made = DcfMigration.Analyze(dcf, null, new MigrationDevice().Eds(), []).Create(new DeviceDocumentService(), NothingDecided).Configuration!;

        made.AdditionalSections.Should().ContainKey("Own");
        made.Comments!.CommentLines[1].Should().Be("Set by hand");
        made.ConnectedModules.Should().BeEmpty("the new version does not have the module");
    }

    [Theory]
    [InlineData(MigrationOutcome.Removed, MigrationChoice.Keep, null)]
    [InlineData(MigrationOutcome.New, MigrationChoice.Keep, "2")]
    [InlineData(MigrationOutcome.ByRule, MigrationChoice.NewDefault, "1")]
    [InlineData(MigrationOutcome.OutOfRange, null, null)]
    [InlineData(MigrationOutcome.OutOfRange, MigrationChoice.Keep, "1")]
    [InlineData(MigrationOutcome.OutOfRange, MigrationChoice.NewDefault, "2")]
    [InlineData(MigrationOutcome.OutOfRange, MigrationChoice.Other, "3")]
    public void The_new_value_follows_from_the_outcome_and_the_decision(MigrationOutcome outcome, MigrationChoice? choice, string? expected)
        => new MigrationItem(outcome, At("0x2000"), At("0x2000"), "P", NewDefault: "2", Kept: "1").NewValue(choice is { } made ? new MigrationDecision(made, "3") : null).Should().Be(expected);

    // A decimal calculates with 28 places; a value below that must not become another one, least of all 0.
    [Theory]
    [InlineData("1e-30", 10, null)]
    [InlineData("1.23456e-26", 10, null)]
    [InlineData("1e-20", 0.0000000001, null)]
    [InlineData("1e-400", 10, null)]
    [InlineData("0", 10, "0")]
    [InlineData("0.0e5", 10, "0")]
    [InlineData("0.001", 10, "0.01")]
    public void A_very_small_number_is_not_calculated_to_zero(string value, double factor, string? expected)
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, CanOpenDataType.Real32, "1");
        MigrationItem item = Single(device, new MigrationDevice().Var(0x2000, CanOpenDataType.Real32, "1"), value, Rule("0x2000", factor: (decimal)factor))!;

        item.Outcome.Should().Be(expected is null ? MigrationOutcome.RuleFailed : MigrationOutcome.ByRule);
        if (expected is not null)
        {
            item.Kept.Should().Be(expected);
        }
    }

    // Rounding the product before the offset is added makes another number of it.
    [Theory]
    [InlineData("1e-28", "0.6", "-0.0000000000000000000000000001", null)]
    [InlineData("1e-28", "1.5", null, null)]
    [InlineData("0.10000000000000000000000000001", null, "-0.1", null)]
    [InlineData("1e-20", "1", "1", "1.00000000000000000001")]
    [InlineData("1e-40", "10000000000000000000000000000", null, "0.000000000001")]
    [InlineData("-2.5", "0.5", "1.25", "0")]
    [InlineData("1e30", "1", null, null)]
    public void A_rule_calculates_without_rounding_on_the_way(string value, string? factor, string? offset, string? expected)
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, CanOpenDataType.Real32, "1");
        MigrationRule rule = Rule("0x2000", factor: Number(factor), offset: Number(offset));
        MigrationItem item = Single(device, new MigrationDevice().Var(0x2000, CanOpenDataType.Real32, "1"), value, rule)!;

        item.Outcome.Should().Be(expected is null ? MigrationOutcome.RuleFailed : MigrationOutcome.ByRule);
        if (expected is not null)
        {
            item.Kept.Should().Be(expected);
        }

        static decimal? Number(string? text) => text is null ? null : decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    // The device must get what the rule says, down to the last bit of its data type.
    [Theory]
    [InlineData(CanOpenDataType.Real64, "1.0000000000004e-16", null)]
    [InlineData(CanOpenDataType.Real32, "1.0000000000004e-16", "0.0000000000000001")]
    [InlineData(CanOpenDataType.Real64, "1.0000000000004e-10", "0.00000000010000000000004")]
    [InlineData(CanOpenDataType.Real64, "0.1000000000000000055511151231257827", "0.1000000000000000055511151231")]
    [InlineData(CanOpenDataType.Real64, ".-1", null)]
    [InlineData(CanOpenDataType.Real64, ".+2", null)]
    [InlineData(CanOpenDataType.Real64, "-+1", null)]
    [InlineData(CanOpenDataType.Real64, ".", null)]
    [InlineData(CanOpenDataType.Real64, "-.1", "-0.1")]
    [InlineData(CanOpenDataType.Real64, "+5.", "5")]
    public void A_factor_of_one_changes_no_value(ushort type, string value, string? expected)
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, type, "1");
        DcfMigration migration = Analyze(device, new MigrationDevice().Var(0x2000, type, "1"), [("0x2000", value)], Rule("0x2000", factor: 1));

        MigrationItem item = migration.Items.Single(i => i.Source == At("0x2000"));
        item.Outcome.Should().Be(expected is null ? MigrationOutcome.RuleFailed : MigrationOutcome.ByRule);
        if (expected is not null)
        {
            migration.Create(new DeviceDocumentService(), NothingDecided).ObjectDictionary.Objects[0x2000].ParameterValue.Should().Be(expected);
        }
    }

    // Two mappings change their numbers, and a variable goes to the first place of the one that has one entry. The
    // 2 does not fit there, which takes the variable with it. The 0 that goes the other way is no question of its own,
    // whichever of the two mappings comes first.
    [Theory]
    [InlineData(0x1A00, 0x1A01)]
    [InlineData(0x1A01, 0x1A00)]
    public void What_a_mapping_that_is_replaced_took_does_not_ask_about_the_other_one(int two, int one)
    {
        MigrationDevice Device() => new MigrationDevice().Var(0x2000, U8, "0", mappable: true).Var(0x2050, U16, "0", mappable: true)
            .Mapping((ushort)two, "0x20000008", "0x20500010").Mapping((ushort)one, "0x20000008").Var(0x2100, U32, "0x20000008");
        MigrationRule[] rules = [Rule($"0x{two:X4}:00", $"0x{one:X4}:00"), Rule($"0x{one:X4}:00", $"0x{two:X4}:00"), Rule("0x2100", $"0x{one:X4}:01")];
        DcfMigration migration = Analyze(Device(), Device(), [($"0x{one:X4}:00", "0"), ("0x2100", "0")], rules);

        migration.Items.Single(i => i.Source == At($"0x{one:X4}:00")).Should().Match<MigrationItem>(i => !i.NeedsDecision && i.Outcome == MigrationOutcome.ByRule && i.Kept == "0");
        migration.Items.Single(i => i.Source == At("0x2100")).Should().Match<MigrationItem>(i => i.IsDefaultOnly && i.Mapping == two);
    }

    // The number of a mapping goes elsewhere and a variable becomes its number: one entry of the two the new
    // version has, or more places than there are. It is no entry of the mapping, and decided with it all the same.
    [Theory]
    [InlineData("1")]
    [InlineData("3")]
    public void A_number_from_a_variable_is_decided_with_the_PDO_mapping_it_counts(string number)
    {
        MigrationDevice Device() => new MigrationDevice().Var(0x2000, U8, "0", mappable: true).Var(0x2050, U16, "0", mappable: true)
            .Mapping(0x1A00, "0x20000008", "0x20500010").Mapping(0x1A01, "0x20000008", "0x20500010").Var(0x2100, U8, "2");
        DcfMigration migration = Analyze(Device(), Device(), [("0x2100", number)], Rule("0x1A00:00", "0x1A01:00"), Rule("0x2100", "0x1A00:00"));

        migration.Items.Single(i => i.Source == At("0x2100")).Should().Match<MigrationItem>(i => i.NeedsDecision && i.Mapping == 0x1A00 && i.Kept == number);
    }

    // A variable becomes the number of a mapping and counts a third entry the new version has and leaves off. Each
    // of the three can be mapped; together they must fit into one frame.
    [Theory]
    [InlineData(false, "0x20010020", true)] // 32 + 32 + 8 bits
    [InlineData(true, "0x20010020", true)]
    [InlineData(false, "0x20500010", false)] // 32 + 16 + 8 bits
    [InlineData(true, "0x20500010", false)]
    public void A_number_from_a_variable_does_not_count_more_than_a_frame_holds(bool goesElsewhere, string second, bool isReplaced)
    {
        MigrationDevice Device()
        {
            MigrationDevice device = new MigrationDevice().Var(0x2000, U32, "0", mappable: true).Var(0x2001, U32, "0", mappable: true).Var(0x2002, U8, "0", mappable: true)
                .Var(0x2050, U16, "0", mappable: true).Mapping(0x1A00, "0x20000020", second, "0x20020008").Mapping(0x1A01, "0x20000020", second, "0x20020008").Var(0x2100, U8, "2");
            device.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "2";
            return device;
        }

        MigrationRule[] rules = [Rule("0x2100", "0x1A00:00"), .. goesElsewhere ? new[] { Rule("0x1A00:00", "0x1A01:00") } : []];
        DcfMigration migration = Analyze(Device(), Device(), [("0x1A00:00", "0"), ("0x2100", "3")], rules);

        migration.Items.Single(i => i.Source == At("0x2100")).Should().Match<MigrationItem>(i => i.IsDefaultOnly == isReplaced && i.Kept == "3");
    }

    // The same where the entry that makes it too long is one of the configuration: the mapping was off, and the
    // variable would switch it on with that entry.
    [Theory]
    [InlineData("2", "0x20010020", true)] // 32 + 32 + 8 bits
    [InlineData("2", "0x20510010", false)] // 32 + 16 + 8 bits
    [InlineData("3", "0x20010020", true)] // the number the new version has itself
    [InlineData("3", "0x20510010", false)]
    public void A_number_from_a_variable_does_not_count_own_entries_that_are_more_than_a_frame_holds(string standard, string own, bool isReplaced)
    {
        MigrationDevice Device()
        {
            MigrationDevice device = new MigrationDevice().Var(0x2000, U32, "0", mappable: true).Var(0x2001, U32, "0", mappable: true).Var(0x2002, U8, "0", mappable: true)
                .Var(0x2050, U16, "0", mappable: true).Var(0x2051, U16, "0", mappable: true).Mapping(0x1A00, "0x20000020", "0x20500010", "0x20020008").Var(0x2100, U8, "2");
            device.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = standard;
            return device;
        }

        DcfMigration migration = Analyze(Device(), Device(), [("0x1A00:00", "0"), ("0x1A00:02", own), ("0x2100", "3")], Rule("0x2100", "0x1A00:00"));

        // Where the 3 is what the new version has anyway, it is the entry that cannot stay.
        migration.Items.Single(i => i.Source == At("0x1A00:02")).Should().Match<MigrationItem>(i => i.IsDefaultOnly == isReplaced && i.NeedsDecision == isReplaced);
        migration.Items.Single(i => i.Source == At("0x2100")).IsDefaultOnly.Should().Be(isReplaced && standard == "2");
    }

    // Everything that can be kept is kept; then the document is saved and read again.
    private static async Task<bool> FitsAFrameReopened(DcfMigration migration)
    {
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.CanKeep && !i.IsDefaultOnly ? MigrationChoice.Keep : MigrationChoice.NewDefault)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            return PdoLayout.Of(reopened, PdoReader.Read(reopened).Single()) is not null;
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static MigrationDevice Framed() => new MigrationDevice().Var(0x2000, U32, "0", mappable: true).Var(0x2001, U32, "0", mappable: true)
        .Var(0x2002, U8, "0", mappable: true).Var(0x2003, U16, "0", mappable: true).Var(0x2050, U16, "0", mappable: true).Var(0x2051, U16, "0", mappable: true)
        .Mapping(0x1A00, "0x20000020", "0x20500010", "0x20020008").Var(0x2100, U32, "0");

    // The number stays as it is, and a single entry that a rule brings from a variable makes the frame too long.
    [Theory]
    [InlineData("0x20010020", true)] // 32 + 32 + 8 bits
    [InlineData("0x20510010", false)] // 32 + 16 + 8 bits
    public async Task An_entry_from_a_variable_does_not_make_more_than_a_frame_holds(string entry, bool isReplaced)
    {
        DcfMigration migration = Analyze(Framed(), Framed(), [("0x2100", entry)], Rule("0x2100", "0x1A00:02"));

        migration.Items.Single(i => i.Source == At("0x2100")).Should().Match<MigrationItem>(i => i.IsDefaultOnly == isReplaced && i.NeedsDecision == isReplaced);
        (await FitsAFrameReopened(migration)).Should().BeTrue();
    }

    // An entry in use goes to a variable, and its place has the entry of the new version. What stays is judged
    // with that one.
    [Theory]
    [InlineData("0x20010020", true)] // 32 of the new version + 32 + 8 bits
    [InlineData("0x20510010", false)]
    public async Task What_stays_of_a_mapping_whose_entry_goes_to_a_variable_fits_a_frame(string second, bool isReplaced)
    {
        DcfMigration migration = Analyze(Framed(), Framed(), [("0x1A00:01", "0x20030010"), ("0x1A00:02", second)], Rule("0x1A00:01", "0x2100"));

        migration.Items.Single(i => i.Source == At("0x1A00:02")).Should().Match<MigrationItem>(i => i.CanKeep == !isReplaced && i.IsDefaultOnly == isReplaced);
        (await FitsAFrameReopened(migration)).Should().BeTrue();
    }

    private static MigrationDevice Received() => new MigrationDevice().Var(0x2000, U16, "0", mappable: true).Var(0x2050, U16, "0", mappable: true)
        .Mapping(0x1600, "0x20000010", "0x20500010").Var(0x2200, U8, "0").Var(0x2201, U32, "0");

    // A variable may hold any number. As the number of a mapping it is one only within what a mapping can count.
    [Theory]
    [InlineData("65", true)]
    [InlineData("2", false)]
    [InlineData("254", false)] // the two numbers that say the PDO is multiplexed
    [InlineData("255", false)]
    public void A_number_from_a_variable_that_no_mapping_can_count_is_replaced(string number, bool isReplaced)
    {
        DcfMigration migration = Analyze(Received(), Received(), [("0x1600:00", "0"), ("0x2200", number)], Rule("0x2200", "0x1600:00"));

        migration.Items.Single(i => i.Source == At("0x2200")).Should().Match<MigrationItem>(i => i.IsDefaultOnly == isReplaced && !i.CanKeep == isReplaced);
    }

    // A dummy of no length parses, and leaves a PDO nothing can be laid out for.
    [Theory]
    [InlineData("0x00050000", true)]
    [InlineData("0x00050008", false)]
    public async Task A_dummy_of_no_length_is_no_entry(string dummy, bool isReplaced)
    {
        DcfMigration migration = Analyze(Received(), Received(), [("0x2201", dummy)], Rule("0x2201", "0x1600:02"));

        migration.Items.Single(i => i.Source == At("0x2201")).Should().Match<MigrationItem>(i => i.NeedsDecision == isReplaced && !i.CanKeep == isReplaced);
        (await FitsAFrameReopened(migration)).Should().BeTrue();
    }

    // The number of a mapping goes to a record that is no mapping and cannot be set there. What the record has
    // is not the mapping's.
    [Fact]
    public void A_number_that_goes_to_an_object_that_is_no_mapping_does_not_take_its_values()
    {
        MigrationDevice Device() => Mapped(0x2000, U16, "0x20000010", "0x20500010").Record(0x2100, (0, U8, "1", AccessType.ReadOnly), (1, U16, "10", AccessType.ReadWrite));
        DcfMigration migration = Analyze(Device(), Device(), [("0x2100:01", "42")], Rule("0x1A00:00", "0x2100:00"));

        migration.Items.Single(i => i.Source == At("0x2100:01")).Should().Match<MigrationItem>(i => !i.NeedsDecision && i.Mapping == null && i.Kept == "42");
    }

    // The number of a mapping goes to a variable that is no mapping. What it says there counts nothing: it can
    // be kept as any other value.
    [Theory]
    [InlineData("2")]
    [InlineData("1")]
    public void A_number_that_goes_to_a_variable_is_a_value_like_any_other(string number)
    {
        MigrationDevice Device() => Mapped(0x2000, U16, "0x20000010", "0x20500010").Var(0x2100, U8, "0");
        DcfMigration migration = Analyze(Device(), Device(), [("0x1A00:00", number)], Rule("0x1A00:00", "0x2100"));
        migration.Items.Single(i => i.Source == At("0x1A00:00")).Should().Match<MigrationItem>(i => !i.IsDefaultOnly && i.CanKeep && i.Kept == number);
    }

    // The new version has the two entries the other way round, which is a question of its own. It does not decide
    // about the number that went to the variable.
    [Fact]
    public void A_number_that_goes_to_a_variable_is_not_decided_with_the_mapping_it_left()
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x20500010").Var(0x2100, U8, "0");
        MigrationDevice next = Mapped(0x2000, U16, "0x20500010", "0x20000010").Var(0x2100, U8, "0");
        DcfMigration migration = Analyze(old, next, [("0x1A00:00", "2")], Rule("0x1A00:00", "0x2100"));

        migration.Items.Single(i => i.Source == At("0x1A00:00")).Should().Match<MigrationItem>(i => i.NeedsDecision && i.CanKeep && i.Mapping == null);
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.Source == At("0x1A00:00") ? MigrationChoice.Keep : MigrationChoice.NewDefault)));
        made.ObjectDictionary.Objects[0x2100].ParameterValue.Should().Be("2");
    }

    // The configuration has the entries the other way round, with the number it started with or one that was set.
    // The first is not taken to the variable unasked because the mapping is an own one: the variable starts
    // with another value, which is a question. The second was set and goes there.
    [Theory]
    [InlineData(null, MigrationChoice.NewDefault, null)]
    [InlineData(null, MigrationChoice.Keep, "2")]
    [InlineData("1", MigrationChoice.Keep, "1")]
    public void A_number_that_goes_to_a_variable_from_an_own_mapping_is_asked_about(string? number, MigrationChoice choice, string? expected)
    {
        MigrationDevice Device() => Mapped(0x2000, U16, "0x20000010", "0x20500010").Var(0x2100, U8, "0");
        (string, string)[] values = [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20000010"), .. number is null ? [] : new[] { ("0x1A00:00", number) }];
        DcfMigration migration = Analyze(Device(), Device(), values, Rule("0x1A00:00", "0x2100"));

        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.IsDefaultOnly ? MigrationChoice.NewDefault : choice)));
        migration.Items.Single(i => i.Source == At("0x1A00:00")).Should().Match<MigrationItem>(i => i.NeedsDecision == (number == null) && i.CanKeep && i.Mapping == null);
        string? written = made.ObjectDictionary.Objects[0x2100].ParameterValue;
        (string.IsNullOrEmpty(written) ? null : written).Should().Be(expected);
    }

    // An entry of a mapping goes to a variable that is no mapping, and the new version leaves the mapping off or
    // has other entries. What becomes of the mapping does not decide about the value in the variable.
    [Theory]
    [InlineData("0", "0x20000010", "0x20500010")]
    [InlineData("2", "0x20510010", "0x20510010")]
    public void An_entry_that_goes_to_a_variable_is_not_decided_with_the_mapping_it_left(string count, string first, string second)
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x20500010").Var(0x2100, U32, "0");
        MigrationDevice next = Mapped(0x2000, U16, first, second).Var(0x2100, U32, "0");
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = count;
        DcfMigration migration = Analyze(old, next, [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20000010")], Rule("0x1A00:01", "0x2100"));

        migration.Items.Single(i => i.Source == At("0x1A00:01")).Should().Match<MigrationItem>(i => !i.IsDefaultOnly && i.CanKeep && i.Mapping == null && i.Kept == "0x20500010");
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision)
            .ToDictionary(i => i.Source!.Value, i => new MigrationDecision(i.IsDefaultOnly ? MigrationChoice.NewDefault : MigrationChoice.Keep)));
        made.ObjectDictionary.Objects[0x2100].ParameterValue.Should().Be("0x20500010");
    }

    // In the variable the value names nothing: it is not judged as an entry of a PDO there, which the object it
    // named could not be received in, and it does not follow that object to where a rule moves it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_entry_that_goes_to_a_variable_is_a_number_there(bool isMoved)
    {
        MigrationDevice Device(ushort mapped) => new MigrationDevice().Var(mapped, U16, "0", AccessType.ReadOnly, mappable: true).Var(0x2050, U16, "0", mappable: true)
            .Mapping(0x1A00, "0x20500010", $"0x{mapped:X4}0010").Var(0x2100, U32, "0");
        MigrationRule[] rules = [Rule("0x1A00:01", "0x2100"), .. isMoved ? new[] { Rule("0x2000", "0x2010") } : []];
        DcfMigration migration = Analyze(Device(0x2000), Device(isMoved ? (ushort)0x2010 : (ushort)0x2000), [("0x1A00:01", "0x20000010")], rules);

        migration.Items.Single(i => i.Source == At("0x1A00:01")).Should().Match<MigrationItem>(i => !i.NeedsDecision && i.Outcome == MigrationOutcome.ByRule && i.Kept == "0x20000010");
    }

    // A fixed variable that happens to hold the number of the moved object does not have the value: the number is
    // not followed there, so the value that cannot be written is still said.
    [Theory]
    [InlineData(AccessType.Constant, "0x20100010", true)]
    [InlineData(AccessType.Constant, "0x20000010", false)] // the variable has the number already
    [InlineData(AccessType.ReadOnly, "0x20000010", false)]
    public void An_entry_that_goes_to_a_fixed_variable_is_not_followed_to_the_value_there(AccessType fixedAs, string there, bool isLost)
    {
        MigrationDevice Device(ushort mapped, AccessType access, string number) => new MigrationDevice().Var(mapped, U16, "0", AccessType.ReadOnly, mappable: true)
            .Var(0x2050, U16, "0", mappable: true).Mapping(0x1A00, "0x20500010", $"0x{mapped:X4}0010").Var(0x2100, U32, number, access);
        DcfMigration migration = Analyze(
            Device(0x2000, AccessType.ReadWrite, "0"), Device(0x2010, fixedAs, there), [("0x1A00:01", "0x20000010")], [Rule("0x1A00:01", "0x2100"), Rule("0x2000", "0x2010")]);

        migration.Items.Any(i => i.Source == At("0x1A00:01") && i.Outcome == MigrationOutcome.ReadOnly).Should().Be(isLost);
    }

    // The variable is no PDO of either direction: what could only be received is not refused there.
    [Fact]
    public void An_entry_of_a_receive_PDO_that_goes_to_a_variable_is_not_judged_as_sent()
    {
        MigrationDevice Device() => new MigrationDevice().Var(0x2000, U16, "0", AccessType.WriteOnly, mappable: true).Var(0x2050, U16, "0", mappable: true)
            .Mapping(0x1600, "0x20500010", "0x20000010").Var(0x2100, U32, "0");
        DcfMigration migration = Analyze(Device(), Device(), [("0x1600:01", "0x20000010")], [Rule("0x1600:01", "0x2100")]);

        migration.Items.Single(i => i.Source == At("0x1600:01")).Should().Match<MigrationItem>(i => !i.NeedsDecision && i.Outcome == MigrationOutcome.ByRule && i.Kept == "0x20000010");
    }

    private static MigrationDevice WithMapping(AccessType entryAccess, params string[] entries)
    {
        MigrationDevice device = Mapped(0x2000, U16, entries);
        device.Sheet.ObjectDictionary.Objects[0x1800] = new MigrationDevice().Record(0x1800, (0, U8, "2", AccessType.ReadOnly), (1, U32, "$NODEID+0x180", AccessType.ReadWrite))
            .Sheet.ObjectDictionary.Objects[0x1800];
        device.Sheet.ObjectDictionary.OptionalObjects.Add(0x1800);
        device.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[(byte)entries.Length].AccessType = entryAccess;
        return device;
    }

    public static TheoryData<MigrationDeviceChange> Shortened => new()
    {
        new MigrationDeviceChange("one entry less", AccessType.ReadWrite, ["0x20000010"]),
        new MigrationDeviceChange("an entry that is fixed", AccessType.Constant, ["0x20000010", "0x20000010"]),
    };

    // The number of entries would be taken over, and one of the entries it counts would not.
    [Theory]
    [MemberData(nameof(Shortened))]
    public async Task An_own_mapping_the_new_version_has_no_place_for_is_replaced_as_a_whole(MigrationDeviceChange change)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(change.Access, change.Entries);
        DcfMigration migration = Analyze(old, next, [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20500010")]);

        MigrationItem[] asked = [.. migration.Items.Where(i => i.NeedsDecision)];

        asked.Should().NotBeEmpty().And.OnlyContain(i => i.Outcome == MigrationOutcome.MappingBroken && !i.CanKeep && i.IsDefaultOnly && i.Mapping == 0x1A00);
        migration.DecidedWith(asked[0]).Should().Equal(asked);
        var service = new DeviceDocumentService();
        migration.Invoking(m => m.Create(service, asked.ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.Other, "2")))).Should().Throw<InvalidOperationException>();
        migration.Invoking(m => m.Create(service, NothingDecided)).Should().Throw<InvalidOperationException>();
        migration.Invoking(m => m.Create(service, asked.ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.Keep)))).Should().Throw<InvalidOperationException>();

        DeviceDocument made = migration.Create(service, asked.ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            Pdo pdo = PdoReader.Read(reopened).Single();
            PdoLayout.Of(reopened, pdo).Should().NotBeNull();
            pdo.MappedCount.Should().Be(change.Entries.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The places are all there, but the new version starts with one entry and does not let 0x2000 be mapped.
    [Fact]
    public async Task An_own_mapping_with_a_broken_entry_is_kept_or_replaced_as_a_whole()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20500010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20500010", "0");
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "1";
        next.Sheet.ObjectDictionary.Objects[0x2000].PdoMapping = false;
        DcfMigration migration = Analyze(old, next, [("0x1A00:01", "0x20000010"), ("0x1A00:02", "0x20500010")]);
        MigrationItem[] asked = [.. migration.Items.Where(i => i.NeedsDecision)];

        asked.Select(i => i.Source).Should().Equal(At("0x1A00:00"), At("0x1A00:01"), At("0x1A00:02"));
        asked.Should().OnlyContain(i => i.Outcome == MigrationOutcome.MappingBroken && i.CanKeep && !i.IsDefaultOnly && i.Mapping == 0x1A00);
        var service = new DeviceDocumentService();
        DeviceDocument Create(MigrationChoice choice) => migration.Create(service, asked.ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(choice)));
        Get(Create(MigrationChoice.Keep), "0x1A00:01").Should().Be("0x20000010");
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(Create(MigrationChoice.NewDefault), path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            Pdo pdo = PdoReader.Read(reopened).Single();
            pdo.MappedCount.Should().Be(1);
            PdoLayout.Of(reopened, pdo).Should().NotBeNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_broken_entry_that_is_not_in_use_is_a_question_of_its_own()
    {
        MigrationDevice device = WithMapping(AccessType.ReadWrite, "0x20500010", "0x20500010");

        Analyze(device, device, [("0x1A00:00", "1"), ("0x1A00:02", "0x20510010")]).Items.Where(i => i.NeedsDecision)
            .Should().ContainSingle().Which.Should().Match<MigrationItem>(i => i.Source == At("0x1A00:02") && i.Mapping == null);
    }

    [Theory]
    [InlineData("1", "0x20500010", false)] // the entry that is gone was not in use
    [InlineData("0", "0x20500010", false)] // switched off
    [InlineData("255", "0x20500010", false)] // no number of entries
    [InlineData("no number", "0x20500010", false)]
    [InlineData("2", "0x20500010", true)]
    [InlineData(null, "0x20500010", true)] // the default counts
    public void Only_the_entries_in_use_need_a_place(string? count, string first, bool isAsked)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");

        Analyze(old, next, [("0x1A00:01", first), .. count is null ? Array.Empty<(string, string)>() : [("0x1A00:00", count)]])
            .Items.Any(i => i.Outcome == MigrationOutcome.MappingBroken).Should().Be(isAsked);
    }

    [Theory]
    [InlineData("2", "1", false)] // the entry without a place is given up on purpose
    [InlineData("1", "2", true)]
    public void A_rule_for_the_number_of_entries_says_which_need_a_place(string from, string to, bool isAsked)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");

        DcfMigration migration = Analyze(old, next, [("0x1A00:00", from), ("0x1A00:01", "0x20500010")], Rule("0x1A00:00", values: (from, to)));

        migration.Items.Any(i => i.IsDefaultOnly).Should().Be(isAsked);
        if (!isAsked)
        {
            DeviceDocument made = migration.Create(new DeviceDocumentService(), NothingDecided);
            Get(made, "0x1A00:01").Should().Be("0x20500010");
            PdoLayout.Of(made, PdoReader.Read(made).Single()).Should().NotBeNull();
        }
    }

    [Fact]
    public void An_entry_that_moves_and_leaves_a_counted_place_to_the_new_version_is_a_question()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "2";

        Analyze(old, next, [("0x1A00:01", "0x20500010")], Rule("0x1A00:01", "0x1A00:02")).Items.Where(i => i.NeedsDecision)
            .Should().OnlyContain(i => i.Outcome == MigrationOutcome.MappingBroken && i.CanKeep && !i.IsDefaultOnly && i.Mapping == 0x1A00).And.NotBeEmpty();
    }

    // The entry has the same value in both versions; only the number of entries switches it on.
    [Theory]
    [InlineData("1", false, U16, "PDO002")]
    [InlineData("1", true, U32, "PDO003")]
    [InlineData("2", false, U16, "PDO002")] // the DCF follows the old default
    public async Task An_entry_the_new_version_leaves_off_and_cannot_map_is_not_switched_on_unasked(string oldCount, bool isMappable, ushort type, string code)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20500010"), next = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20500010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = oldCount;
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "1";
        (next.Sheet.ObjectDictionary.Objects[0x2050].PdoMapping, next.Sheet.ObjectDictionary.Objects[0x2050].DataType) = (isMappable, type);
        DcfMigration migration = Analyze(old, next, [("0x1A00:00", "2")]);

        MigrationItem asked = migration.Items.Single(i => i.NeedsDecision);

        asked.Should().Match<MigrationItem>(i => i.Source == At("0x1A00:00") && i.Outcome == MigrationOutcome.MappingBroken && i.Mapping == 0x1A00 && i.CanKeep);
        migration.Invoking(m => m.Create(new DeviceDocumentService(), NothingDecided)).Should().Throw<InvalidOperationException>();
        (await Findings(migration, MigrationChoice.NewDefault, 1)).Should().NotContain(c => c.StartsWith("PDO", StringComparison.Ordinal));
        (await Findings(migration, MigrationChoice.Keep, 2)).Should().Contain(code);
    }

    // The object 0x2051 cannot be mapped in either version.
    [Theory]
    [InlineData("0x20510010", "1", AccessType.Constant, true)] // fixed, so it is no parameter to be taken over
    [InlineData("0x20510010", null, AccessType.ReadWrite, true)]
    [InlineData("0x20510010", "many", AccessType.ReadWrite, true)]
    [InlineData("0x20510010", "2", AccessType.ReadWrite, false)] // the new version has it in use itself
    [InlineData("0x00050010", "1", AccessType.ReadWrite, true)] // a dummy entry, in what is sent
    [InlineData("nothing", "1", AccessType.ReadWrite, true)] // no value of the data type
    [InlineData("nothing", "1", AccessType.Constant, true)]
    [InlineData("0", "2", AccessType.ReadWrite, false)] // the new version counts an empty place itself
    public void Only_an_entry_that_is_switched_on_and_cannot_be_mapped_is_asked_for(string entry, string? newCount, AccessType access, bool isAsked)
    {
        MigrationDevice old = WithMapping(access, "0x20000010", entry), next = WithMapping(access, "0x20000010", entry);
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = newCount;

        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Any(i => i.Source == At("0x1A00:00") && i.Outcome == MigrationOutcome.MappingBroken).Should().Be(isAsked);
    }

    // What the second entry names may be mapped, but only in one direction. Without the question the file
    // had a layout and a finding.
    [Theory]
    [InlineData(0x1A00, "0x20500010", AccessType.WriteOnly, true)]
    [InlineData(0x1600, "0x20500010", AccessType.WriteOnly, false)]
    [InlineData(0x1A00, "0x20500010", AccessType.ReadOnly, false)]
    [InlineData(0x1600, "0x20500010", AccessType.ReadOnly, true)]
    [InlineData(0x1A00, "0x00050008", AccessType.ReadWrite, true)]
    [InlineData(0x1600, "0x00050008", AccessType.ReadWrite, false)]
    public async Task An_entry_is_switched_on_unasked_only_in_the_direction_it_can_be_mapped(ushort parameter, string entry, AccessType access, bool isAsked)
    {
        MigrationDevice Version()
        {
            MigrationDevice device = new MigrationDevice().Var(0x2000, U16, "0", mappable: true).Var(0x2050, U16, "0", mappable: true)
                .Record((ushort)(parameter - 0x200), (0, U8, "2", AccessType.ReadOnly), (1, U32, "$NODEID+0x200", AccessType.ReadWrite)).Mapping(parameter, "0x20000010", entry);
            device.Sheet.ObjectDictionary.Objects[parameter].SubObjects[0].DefaultValue = "1";
            device.Sheet.ObjectDictionary.DummyUsage[5] = true;
            return device;
        }

        MigrationDevice old = Version(), next = Version();
        CanOpenObject mapped = next.Sheet.ObjectDictionary.Objects[0x2050];
        (mapped.AccessType, mapped.PdoMapping) = (access, true);
        DcfMigration migration = Analyze(old, next, [($"0x{parameter:X4}:00", "2")]);

        migration.Items.Any(i => i.NeedsDecision).Should().Be(isAsked);
        (await Findings(migration, MigrationChoice.NewDefault, isAsked ? 1 : 2)).Should().NotContain(c => c.StartsWith("PDO", StringComparison.Ordinal));
        if (isAsked)
        {
            (await Findings(migration, MigrationChoice.Keep, 2)).Should().Contain("PDO002");
        }
    }

    // An XDD can say the direction beside the access type.
    [Theory]
    [InlineData(PdoMappingMode.Rpdo, true)]
    [InlineData(PdoMappingMode.Tpdo, false)]
    public void An_own_entry_that_the_new_version_maps_only_the_other_way_is_a_decision(PdoMappingMode mode, bool isAsked)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        CanOpenObject mapped = next.Sheet.ObjectDictionary.Objects[0x2050];
        (mapped.AccessType, mapped.PdoMappingMode) = (AccessType.Constant, mode);
        mapped.PdoMapping = true;

        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Any(i => i.Outcome == MigrationOutcome.MappingBroken).Should().Be(isAsked);
    }

    // An empty place is there, but it is no entry. The validation says nothing about it.
    [Theory]
    [InlineData("1", "2", "1", "0")] // a rule counts it
    [InlineData("2", null, "1", "0")] // the DCF counts it already
    [InlineData("2", null, "2", "0x20500010")] // and the new version has an entry there
    public async Task An_empty_place_is_not_counted_unasked(string oldCount, string? ruleCount, string newCount, string newEntry)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0"), next = WithMapping(AccessType.ReadWrite, "0x20000010", newEntry);
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "1";
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[2].DefaultValue = "0x20500010";
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = newCount;
        DcfMigration migration = Analyze(
            old, next, [("0x1A00:00", oldCount), ("0x1A00:02", "0")], ruleCount is null ? [] : [Rule("0x1A00:00", values: (oldCount, ruleCount))]);

        migration.Items.Where(i => i.NeedsDecision).Should().ContainSingle().Which.Should().Match<MigrationItem>(i => i.Outcome == MigrationOutcome.MappingBroken && i.Mapping == 0x1A00);
        migration.Invoking(m => m.Create(new DeviceDocumentService(), NothingDecided)).Should().Throw<InvalidOperationException>();
        await Findings(migration, MigrationChoice.NewDefault, newCount == "1" ? 1 : 2); // with a layout
    }

    // The rule for the number of entries leaves one, and another rule says which.
    [Fact]
    public void A_later_entry_that_moves_into_the_place_that_is_left_is_kept()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        DcfMigration migration = Analyze(
            old, next, [("0x1A00:02", "0x20500010")], Rule("0x1A00:00", values: ("2", "1")), Rule("0x1A00:02", "0x1A00:01"));

        migration.Items.Should().NotContain(i => i.Outcome == MigrationOutcome.MappingBroken || i.IsDefaultOnly);
        DeviceDocument made = migration.Create(new DeviceDocumentService(), migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.Keep)));
        (Get(made, "0x1A00:00") ?? "1", Get(made, "0x1A00:01")).Should().Be(("1", "0x20500010"));
    }

    [Fact]
    public void A_mapping_whose_number_of_entries_is_fixed_at_another_is_replaced()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010");
        CanOpenSubObject count = next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0];
        (count.DefaultValue, count.AccessType) = ("1", AccessType.Constant);

        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Should().Contain(i => i.Source == At("0x1A00:01") && i.IsDefaultOnly);

        // A rule that leads to the fixed number says that the first entry is to be kept.
        MigrationItem[] items = [.. Analyze(old, next, [("0x1A00:00", "2"), ("0x1A00:01", "0x20500010")], Rule("0x1A00:00", values: ("2", "1"))).Items];
        items.Should().NotContain(i => i.NeedsDecision || i.Outcome == MigrationOutcome.ReadOnly);
        items.Single(i => i.Source == At("0x1A00:01")).Kept.Should().Be("0x20500010");
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    public void A_number_of_entries_that_moves_to_the_place_of_an_entry_counts_nothing(string count)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010", "0x20000010");

        Analyze(old, next, [("0x1A00:00", count), ("0x1A00:01", "0x20500010")], Rule("0x1A00:00", "0x1A00:03")).Items.Should().Contain(i => i.Source == At("0x1A00:01") && i.IsDefaultOnly);
    }

    [Fact]
    public void An_entry_without_a_value_does_not_arrive_where_the_new_version_fixes_one()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.Constant, "0x20000010", "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[2].DefaultValue = null;

        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Should().Contain(i => i.Source == At("0x1A00:01") && i.IsDefaultOnly);
    }

    [Fact]
    public void An_entry_that_is_fixed_at_the_object_a_rule_moved_to_arrives()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = Mapped(0x2010, U16, "0x20100010", "0x20100010");
        next.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[2].AccessType = AccessType.Constant;

        MigrationItem[] items = [.. Analyze(old, next, [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20000010")], Rule("0x2000", "0x2010")).Items.Where(i => i.Source?.Index == 0x1A00)];

        items.Should().NotContain(i => i.NeedsDecision || i.Outcome == MigrationOutcome.ReadOnly);
        items.Single(i => i.Source == At("0x1A00:01")).Kept.Should().Be("0x20500010");
    }

    // The new version counts one entry, and the DCF has emptied it. The rule is about a number that is not stated.
    [Theory]
    [InlineData(null, false)]
    [InlineData("0", false)]
    [InlineData(null, true)] // there is not even the parameter
    public void The_number_of_the_new_version_counts_where_the_old_one_states_none(string? ruled, bool isGone)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = null;
        if (isGone)
        {
            old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects.Remove(0);
        }

        Analyze(old, next, [("0x1A00:01", "0")], ruled is null ? [] : [Rule("0x1A00:00", values: ("1", ruled))]).Items.Where(i => i.NeedsDecision)
            .Should().ContainSingle().Which.Should().Match<MigrationItem>(i => i.Source == At("0x1A00:01") && i.Outcome == MigrationOutcome.MappingBroken);
    }

    [Fact]
    public void A_mapping_without_a_number_that_the_new_version_does_not_have_is_no_broken_mapping()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = null;
        next.Sheet.ObjectDictionary.Objects.Remove(0x1A00);
        next.Sheet.ObjectDictionary.OptionalObjects.Remove(0x1A00);

        Analyze(old, next, [("0x1A00:01", "0x20000010")], []).Items
            .Should().NotContain(i => i.Outcome == MigrationOutcome.MappingBroken);
    }

    // A rule fills an entry from an object that is no mapping. What arrives there names an object like any entry.
    [Theory]
    [InlineData("0x20000010", "1", 0, "0x20000010")] // fits
    [InlineData("0x20010008", "1", 1, "0x20000010")] // an object the new version does not have
    [InlineData("0", "0", 2, "0x20000010")] // an empty place the new number would count
    public void An_entry_a_rule_moves_into_a_mapping_from_elsewhere_is_checked_like_one(string moved, string count, int asked, string made)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        old.Var(0x2100, U32, "0", AccessType.ReadWrite);
        DcfMigration migration = Analyze(old, next, [("0x2100", moved), ("0x1A00:00", count)], [Rule("0x2100", "0x1A00:01")]);

        MigrationItem[] open = [.. migration.Items.Where(i => i.NeedsDecision)];
        open.Should().HaveCount(asked).And.OnlyContain(i => i.Mapping == 0x1A00 || i.Outcome == MigrationOutcome.MappingBroken);
        DeviceDocument result = migration.Create(new DeviceDocumentService(), open.ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(MigrationChoice.NewDefault)));
        (result.ObjectDictionary.Objects[0x1A00].SubObjects[1].ParameterValue ?? result.ObjectDictionary.Objects[0x1A00].SubObjects[1].DefaultValue).Should().Be(made);
    }

    // Entry 3 is off in the old version; moving it does not bring entry 2 along, which is in use.
    [Fact]
    public void An_entry_that_is_off_does_not_stand_in_for_one_in_use()
    {
        string[] entries = ["0x20000010", "0x20000010", "0x20000010"];
        MigrationDevice old = WithMapping(AccessType.ReadWrite, entries), next = WithMapping(AccessType.ReadWrite, entries);
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "2";

        Analyze(old, next, [("0x1A00:01", "0x20500010")], Rule("0x1A00:03", "0x1A00:02")).Items.Should().Contain(i => i.IsDefaultOnly);
    }

    // What a rule makes of the number of entries can be none.
    [Theory]
    [InlineData("2", "200", true)]
    [InlineData("2", "300", true)] // no UNSIGNED8 either
    [InlineData("2", "many", true)]
    [InlineData("2", "-1", true)]
    [InlineData("many", "2", true)] // one now, and more than the new version has
    [InlineData("2", "0", false)] // the mapping is off
    [InlineData("200", "200", false)] // it was none before
    public void A_rule_that_makes_the_number_of_entries_useless_leaves_only_the_new_mapping(string oldCount, string count, bool isDefaultOnly)
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = oldCount;

        MigrationItem[] items = [.. Analyze(old, next, [("0x1A00:01", "0x20500010")], Rule("0x1A00:00", values: (oldCount, count))).Items.Where(i => i.Source?.Index == 0x1A00 && i.NeedsDecision)];

        items.Any(i => i.Source == At("0x1A00:00") && i.IsDefaultOnly && !i.CanKeep).Should().Be(isDefaultOnly);
    }

    // The old mapping counts two entries and has one.
    [Fact]
    public async Task A_mapping_that_counts_an_entry_neither_version_has_is_replaced()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "2";
        DcfMigration migration = Analyze(old, next, [("0x1A00:01", "0x20500010")]);

        migration.Items.Where(i => i.NeedsDecision).Should().HaveCount(2).And.OnlyContain(i => i.IsDefaultOnly && !i.CanKeep && i.Mapping == 0x1A00);
        (await Findings(migration, MigrationChoice.NewDefault, 1)).Should().NotContain(c => c.StartsWith("PDO", StringComparison.Ordinal));
    }

    // Without the gap in the new version, what it has there would be switched on.
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)] // not counted
    public void A_gap_in_the_old_mapping_is_not_filled_by_the_new_version_unasked(byte missing, bool isAsked)
    {
        string[] entries = ["0x20000010", "0x20000010", "0x20000010"];
        MigrationDevice old = WithMapping(AccessType.ReadWrite, entries), next = WithMapping(AccessType.ReadWrite, entries);
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "2";
        old.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects.Remove(missing);

        Analyze(old, next, [("0x1A00:00", "2")]).Items.Any(i => i.Outcome == MigrationOutcome.MappingBroken).Should().Be(isAsked);
    }

    // What the validation says about the migrated DCF once it was saved and opened again.
    private static async Task<string[]> Findings(DcfMigration migration, MigrationChoice choice, int count)
    {
        var service = new DeviceDocumentService();
        DeviceDocument made = migration.Create(service, migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => new MigrationDecision(choice)));
        string path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.dcf");
        try
        {
            await service.SaveAsync(made, path, TestContext.Current.CancellationToken);
            DeviceDocument reopened = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            Pdo pdo = PdoReader.Read(reopened).Single();
            pdo.MappedCount.Should().Be(count);
            PdoLayout.Of(reopened, pdo).Should().NotBeNull();
            string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            return [.. CanOpenIniValidator.ValidateString(text, CanOpenIniFormat.Dcf, path, new CanOpenIniValidationOptions(), TestContext.Current.CancellationToken).Select(i => i.Code)];
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_rule_that_cannot_convert_the_number_of_entries_leaves_it_as_it_is()
    {
        MigrationDevice old = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010"), next = WithMapping(AccessType.ReadWrite, "0x20000010");

        Analyze(old, next, [("0x1A00:01", "0x20500010")], Rule("0x1A00:00", factor: 0.3m)).Items.Should().Contain(i => i.IsDefaultOnly);
    }

    [Fact]
    public void A_mapping_that_does_not_say_how_many_entries_it_has_is_none_to_break()
    {
        MigrationDevice Version(string? count)
        {
            MigrationDevice device = WithMapping(AccessType.ReadWrite, "0x20000010", "0x20000010");
            Dictionary<byte, CanOpenSubObject> entries = device.Sheet.ObjectDictionary.Objects[0x1A00].SubObjects;
            if (count is null)
            {
                entries.Remove(0);
            }
            else
            {
                entries[0].DefaultValue = null;
            }

            return device;
        }

        foreach (MigrationDevice old in new[] { Version(null), Version(string.Empty) })
        {
            Analyze(old, WithMapping(AccessType.ReadWrite, "0x20000010"), [("0x1A00:01", "0x20500010")]).Items.Should().NotContain(i => i.Outcome == MigrationOutcome.MappingBroken);
        }
    }

    // A fixed mapping of the old version may be one to be set in the new one, and starts with its default there.
    [Theory]
    [InlineData("0x20000010", null, false)]
    [InlineData("0x20500010", null, true)]
    [InlineData("0x20500010", "0x20500010", false)] // set against what the EDS says
    public void An_entry_that_was_fixed_does_not_arrive_when_the_default_is_another(string oldEntry, string? newEntry, bool isAsked)
    {
        MigrationDevice old = WithMapping(AccessType.Constant, "0x20000010", oldEntry), next = WithMapping(AccessType.ReadWrite, "0x20000010", newEntry ?? "0x20000010");
        old.Var(0x2052, U16, "0", mappable: true);
        next.Var(0x2052, U16, "0", mappable: true);

        Analyze(old, next, [("0x1A00:01", "0x20500010")]).Items.Any(i => i.Outcome == MigrationOutcome.MappingBroken).Should().Be(isAsked);
        Analyze(old, next, [("0x1A00:01", "0x20500010"), ("0x1A00:02", "0x20520010")]).Items.Should().NotContain(i => i.Outcome == MigrationOutcome.MappingBroken);
    }

    [Fact]
    public void A_mapping_whose_entries_moved_to_two_places_is_none()
    {
        MigrationDevice old = Mapped(0x2000, U16, "0x20000010", "0x20500010"), next = Mapped(0x2000, U16, "0x20000010", "0x20000010").Mapping(0x1A01, "0x20000010", "0x20000010");
        next.Sheet.ObjectDictionary.OptionalObjects.Sort();

        Analyze(old, next, [], Rule("0x1A00:02", "0x1A01:02")).Items.Where(i => i.Source?.Index == 0x1A00 && i.NeedsDecision)
            .Should().OnlyContain(i => i.Outcome == MigrationOutcome.MappingBroken && !i.CanKeep).And.NotBeEmpty();
        Analyze(old, next, [], Rule("0x1A00:00", "0x1A01:00"), Rule("0x1A00:01", "0x1A01:01"), Rule("0x1A00:02", "0x1A01:02")).Items
            .Should().NotContain(i => i.Outcome == MigrationOutcome.MappingBroken);
    }

    /// <summary>What becomes of the mapping of a device in its new version.</summary>
    public sealed record MigrationDeviceChange(string Name, AccessType Access, string[] Entries)
    {
        public override string ToString() => Name;
    }

    // 0x3F800000 is 1.0 in a REAL32 and 1065353216 in an UNSIGNED32.
    [Theory]
    [InlineData(Real, "0x3F800000", U32, "1", true)]
    [InlineData(Real, "0x3FC00000", U32, "0x3FC00000", false)] // 1.5
    [InlineData(Real, "0x7F800000", U32, "0x7F800000", false)] // infinite
    [InlineData(Real, "0xC0000000", I16, "-2", true)]
    [InlineData(Real, "3", U32, "3", true)]
    [InlineData(Real, "0x3FC00000", Real64, "1.5", true)]
    [InlineData(Real, "0.1", Real64, "0.1", true)]
    [InlineData(Real, "0x4D000000", U32, "134217728", true)]
    [InlineData(Real, "0x4D000000", Real64, "134217728", true)] // not 134217730, the shortest text of the REAL32
    [InlineData(Real, "134217730", Real64, "134217728", true)]
    [InlineData(Real, "0x3DCCCCCD", Real64, "0.10000000149011612", true)]
    [InlineData(Real64, "1E-50", Real, "1E-50", false)] // 0 in a REAL32
    [InlineData(Real64, "0x358DEE7A4AD4B81F", Real, "0x358DEE7A4AD4B81F", false)]
    [InlineData(Real64, "16777217", Real, "16777217", false)]
    [InlineData(Real64, "1E300", Real, "1E300", false)]
    [InlineData(Real64, "0.1", Real, "0.1", false)] // another number in each of the two
    [InlineData(Real64, "0.25", Real, "0.25", true)]
    [InlineData(Real64, "0x3FF8000000000000", Real, "1.5", true)]
    [InlineData(U32, "16777217", Real, "16777217", false)] // a REAL32 has 16777216 only
    [InlineData(U32, "16777217", Real64, "16777217", true)]
    [InlineData(U32, "0x10", Text, "16", true)]
    [InlineData(Real, "x", U32, "x", false)]
    [InlineData(Real, "0x1FFFFFFFF", U32, "0x1FFFFFFFF", false)] // too long for a REAL32
    [InlineData(Real, "0x1FFFFFFFF", Real64, "0x1FFFFFFFF", false)] // and another number in a REAL64
    [InlineData(Real, "0x1FFFFFFFF", CanOpenDataType.Unsigned64, "0x1FFFFFFFF", false)]
    [InlineData(Real, "x", Text, "x", true)]
    [InlineData(Real64, "16777216.5", Real, "16777216.5", false)]
    public void A_REAL_is_taken_over_by_its_number_and_not_by_its_bits(ushort from, string value, ushort to, string kept, bool canKeep)
    {
        // A rule that replaces other values says nothing about this one, and hides no question.
        foreach (MigrationRule? rule in new[] { null, Rule("0x2000", values: ("77", "78")) })
        {
            MigrationItem item = Single(new MigrationDevice().Var(0x2000, from, "0"), new MigrationDevice().Var(0x2000, to, "0"), value, rule)!;

            (item.Outcome, item.Kept, item.CanKeep, item.NeedsDecision).Should().Be((MigrationOutcome.DataTypeChanged, kept, canKeep, true));
        }
    }

    // An entry without a data type can hold a number of any length.
    [Theory]
    [InlineData(Real, 40)]
    [InlineData(Real64, 400)]
    public void A_number_beyond_the_range_of_a_REAL_is_a_question(ushort to, int digits)
    {
        string value = new('9', digits);

        MigrationItem item = Single(new MigrationDevice().Var(0x2000, null, "1"), new MigrationDevice().Var(0x2000, to, "1"), value)!;

        (item.Outcome, item.Kept, item.CanKeep).Should().Be((MigrationOutcome.DataTypeChanged, value, false));
    }

    [Theory]
    [InlineData("0x3F800000", "1", null, U32, MigrationOutcome.ByRule, "7")] // replaced by its number
    [InlineData("0x3FC00000", null, 2, U32, MigrationOutcome.ByRule, "3")]
    [InlineData("0x3FC00000", null, 2, Real, MigrationOutcome.ByRule, "3")]
    [InlineData("0x7F800000", null, 2, U32, MigrationOutcome.RuleFailed, null)]
    [InlineData("0x1FFFFFFFF", null, 2, U32, MigrationOutcome.RuleFailed, null)]
    [InlineData("0x4D000000", null, 1, U32, MigrationOutcome.ByRule, "134217728")]
    [InlineData("0x4D000000", null, 2, U32, MigrationOutcome.ByRule, "268435456")]
    [InlineData("0x4D000000", null, 2, Real, MigrationOutcome.ByRule, "268435456")]
    [InlineData("0x4D000000", null, 1, Real64, MigrationOutcome.ByRule, "134217728")]
    [InlineData("134217730", null, 1, U32, MigrationOutcome.ByRule, "134217728")] // what a REAL32 makes of it
    [InlineData("134217730", null, 2, Real, MigrationOutcome.ByRule, "268435456")]
    [InlineData("16777216.4", null, 2, Real, MigrationOutcome.ByRule, "33554432")] // the REAL32 is 16777216
    [InlineData("16777215", null, 2, Real, MigrationOutcome.ByRule, "33554430")]
    [InlineData("16777215", null, 3, Real, MigrationOutcome.RuleFailed, null)] // 50331645, and the device would have 50331644
    [InlineData("0x4B7FFFFF", null, 3, Real, MigrationOutcome.RuleFailed, null)]
    [InlineData("134217730", null, 1, Real64, MigrationOutcome.ByRule, "134217728")]
    [InlineData("0.1", null, 10, U32, MigrationOutcome.ByRule, "1")]
    [InlineData("0x3DCCCCCD", null, 10, U32, MigrationOutcome.RuleFailed, null)] // 1.00000001490116...
    [InlineData("0x3DCCCCCD", null, 1, Real64, MigrationOutcome.ByRule, "0.100000001490116119384765625")]
    public void A_rule_reads_the_number_of_a_bit_pattern(string value, string? replaced, int? factor, ushort to, MigrationOutcome outcome, string? kept)
    {
        MigrationRule rule = replaced is null ? Rule("0x2000", factor: factor) : Rule("0x2000", values: (replaced, "7"));

        MigrationItem item = Single(new MigrationDevice().Var(0x2000, Real, "0"), new MigrationDevice().Var(0x2000, to, "0"), value, rule)!;

        (item.Outcome, item.Kept).Should().Be((outcome, kept));
    }

    // It is the same question without a rule.
    [Theory]
    [InlineData("16777216.5", null)]
    [InlineData("0.1", null)]
    [InlineData("1E-50", null)]
    [InlineData("0.25", "0.25")]
    public void A_rule_that_changes_no_number_does_not_hide_that_a_REAL32_has_another(string value, string? kept)
    {
        foreach (MigrationRule rule in new[] { Rule("0x2000", factor: 1), Rule("0x2000", offset: 0), Rule("0x2000", factor: 1, offset: 0) })
        {
            MigrationItem item = Single(new MigrationDevice().Var(0x2000, Real64, "0"), new MigrationDevice().Var(0x2000, Real, "0"), value, rule)!;

            (item.Outcome, item.Kept).Should().Be((kept is null ? MigrationOutcome.RuleFailed : MigrationOutcome.ByRule, kept));
        }
    }

    // It has 16777216 for what is written as 16777217, and nothing between 16777216 and 16777218. Calculated with what is
    // written, 1 more would be a number it has.
    [Theory]
    [InlineData("1", MigrationOutcome.RuleFailed, null)]
    [InlineData("2", MigrationOutcome.ByRule, "16777218")]
    [InlineData("-16777215.5", MigrationOutcome.ByRule, "0.5")]
    public void An_offset_is_added_to_the_number_a_REAL_has(string offset, MigrationOutcome outcome, string? kept)
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, Real, "0");

        MigrationItem item = Single(device, new MigrationDevice().Var(0x2000, Real, "0"), "16777217", Rule("0x2000", offset: decimal.Parse(offset, System.Globalization.CultureInfo.InvariantCulture)))!;

        (item.Outcome, item.Kept).Should().Be((outcome, kept));
    }

    // A REAL32 has 16777216 only: without a rule that is a question, and a rule that leaves the number as it is does not hide it.
    [Theory]
    [InlineData(U32)]
    [InlineData(Real64)]
    public void A_whole_number_a_REAL32_does_not_have_fails_a_rule(ushort from)
        => Single(new MigrationDevice().Var(0x2000, from, "0"), new MigrationDevice().Var(0x2000, Real, "0"), "16777217", Rule("0x2000", factor: 1))!
            .Outcome.Should().Be(MigrationOutcome.RuleFailed);

    [Theory]
    [InlineData(Real, "0x3F800000", Real, "1.0", true)]
    [InlineData(Real, "0x3F800000", Real, "0x3f800000", true)]
    [InlineData(Real, "0x3F800000", Real, "1065353216", false)]
    [InlineData(Real, "0x3FC00000", Real64, "0x3FF8000000000000", true)]
    [InlineData(Real, "0x3FC00000", Real64, "1.5", true)]
    [InlineData(Real, "0.1", Real64, "0.1", true)]
    [InlineData(Real, "x", Real, "1", false)]
    public void Two_REAL_values_are_the_same_by_their_number(ushort leftType, string left, ushort rightType, string right, bool same)
    {
        ComparedValue.AreEqual(left, leftType, right, rightType).Should().Be(same);
        ComparedValue.AreEqual(right, rightType, left, leftType).Should().Be(same);
    }
}
