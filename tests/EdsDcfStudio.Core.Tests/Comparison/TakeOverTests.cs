using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Comparison;

public sealed class TakeOverTests
{
    private readonly DeviceDocumentService _service = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<DeviceDocument> OpenAsync(string file) => _service.OpenAsync(TestFiles.PathOf(file), Token);

    private TakeOverChange? Prepare(DeviceDocument target, DeviceDocument source, ComparisonEntry entry)
        => TakeOver.Prepare(target, source, [entry], _service.GetPendingText) is { Taken.Count: > 0 } change ? change : null;

    private static ComparisonEntry Entry(DeviceDocument left, DeviceDocument right, ushort index, byte? subIndex = null)
        => DocumentComparison.Compare(left, right).Single(e => e.Index == index && e.SubIndex == subIndex);

    private static bool Differs(DeviceDocument left, DeviceDocument right, ushort index, byte? subIndex = null)
        => DocumentComparison.Compare(left, right).Any(e => e.Index == index && e.SubIndex == subIndex);

    public static TheoryData<string, string> Pairs => new()
    {
        { "sample-device.eds", "sample-sections.eds" },
        { "sample-sections.eds", "sample-device.eds" },
        { "sample-nodeid.eds", "sample-device.eds" },
        { "convert-device.eds", "sample-device.eds" },
        { "sample-device.eds", "convert-device.eds" },
        { "sample-device.eds", "convert-device.xdd" },
        { "sample-node.dcf", "sample-nodeid.dcf" },
        { "sample-nodeid.dcf", "convert-node.dcf" },
        { "sample-node.dcf", "convert-device.eds" },
        { "sample-node.dcf", "convert-device.xdd" },
        { "sample-device.eds", "convert-node.dcf" },
    };

    // Everything the comparison offers, one after the other: what is taken over is gone from the
    // comparison, what is refused leaves the document alone, and taking all back restores it.
    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task What_is_taken_over_is_no_difference_any_more_and_can_be_taken_back(string targetFile, string sourceFile)
    {
        DeviceDocument target = await OpenAsync(targetFile);
        DeviceDocument source = await OpenAsync(sourceFile);
        string original = _service.GetPendingText(target).Text!;
        string untouched = FormatConversion.WriteCanonical(source);
        Stack<TakeOverChange> made = [];

        foreach (ComparisonEntry entry in DocumentComparison.Compare(target, source).Where(e => TakeOver.IsOffered(e, source.Format, target.Format)))
        {
            string before = FormatConversion.WriteCanonical(target);
            TakeOverChange? change = Prepare(target, source, entry);
            FormatConversion.WriteCanonical(target).Should().Be(before, "preparing changes nothing");
            if (change is null)
            {
                TestContext.Current.TestOutputHelper?.WriteLine($"refused: {entry.Kind} {entry.Address} {string.Join(", ", entry.Attributes)}");
                continue;
            }

            change.Apply();
            made.Push(change);
            DocumentComparison.Compare(target, source)
                .Where(e => e.Index == entry.Index && e.SubIndex == entry.SubIndex && (entry.Index is not null || e.Name == entry.Name))
                .SelectMany(e => e.Attributes.Select(a => a.Name).DefaultIfEmpty("all"))
                .Should().BeSubsetOf(entry.Index is null ? ["FileName"] : target.Format.IsConfiguration() ? [] : ["ParameterValue"], entry.Address + entry.Name);
        }

        made.Should().NotBeEmpty();
        _service.GetPendingText(target).Error.Should().BeNull();
        while (made.TryPop(out TakeOverChange? change))
        {
            change.Revert();
        }

        _service.GetPendingText(target).Text.Should().Be(original);
        FormatConversion.WriteCanonical(source).Should().Be(untouched);
    }

    // All of it in one step: the same as one after the other, whatever a save would not keep left out.
    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task Everything_at_once_leaves_only_what_was_refused(string targetFile, string sourceFile)
    {
        DeviceDocument target = await OpenAsync(targetFile);
        DeviceDocument source = await OpenAsync(sourceFile);
        string original = _service.GetPendingText(target).Text!;
        string model = FormatConversion.WriteCanonical(target);
        IReadOnlyList<ComparisonEntry> all = DocumentComparison.Compare(target, source);

        TakeOverChange change = TakeOver.Prepare(target, source, all, _service.GetPendingText);

        FormatConversion.WriteCanonical(target).Should().Be(model, "preparing changes nothing");
        change.Taken.Concat(change.Refused).Should().BeEquivalentTo(all);
        change.Refused.Should().OnlyContain(e => !TakeOver.IsOffered(e, source.Format, target.Format));
        change.Apply();
        _service.GetPendingText(target).Error.Should().BeNull();
        DocumentComparison.Compare(target, source).Where(e => TakeOver.IsOffered(e, source.Format, target.Format)).Should().BeEmpty();
        change.Revert();
        _service.GetPendingText(target).Text.Should().Be(original);
        FormatConversion.WriteCanonical(target).Should().Be(model);
    }

    [Fact]
    public async Task One_difference_that_a_save_would_lose_does_not_keep_the_others_back()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1018].DefaultValue = "2"; // Not written for a RECORD.
        source.ObjectDictionary.Objects[0x1017].DefaultValue = "777";
        source.DeviceInfo.ProductName = "Another product";

        TakeOverChange change = TakeOver.Prepare(target, source, DocumentComparison.Compare(target, source), _service.GetPendingText);

        change.Refused.Select(e => e.Address).Should().Equal("0x1018");
        change.Taken.Select(e => e.Name).Should().Contain("[DeviceInfo]").And.HaveCount(2);
        change.Indexes.Should().BeEquivalentTo([(ushort)0x1017]);
        change.ChangesSections.Should().BeTrue();
    }

    [Fact]
    public async Task An_object_that_a_save_would_lose_does_not_keep_its_sub_objects_back()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1018].DefaultValue = "2"; // Not written for a RECORD.
        source.ObjectDictionary.Objects[0x1018].SubObjects[1].ParameterName = "Another name";

        TakeOverChange change = TakeOver.Prepare(target, source, DocumentComparison.Compare(target, source), _service.GetPendingText);

        change.Refused.Select(e => e.Address).Should().Equal("0x1018");
        change.Taken.Select(e => e.Address).Should().Equal("0x1018:01");
    }

    [Fact]
    public async Task What_a_sub_object_loses_only_because_of_its_object_is_no_reason_against_it()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1018].ParameterName = "Other object";
        source.ObjectDictionary.Objects[0x1018].SubObjects[1].ParameterName = "Other sub-object";

        TakeOverChange change = TakeOver.Prepare(target, source, DocumentComparison.Compare(target, source), Render);

        change.Refused.Select(e => e.Address).Should().Equal("0x1018");
        change.Taken.Select(e => e.Address).Should().Equal("0x1018:01");

        // With the other object both names are lost.
        PendingText Render(DeviceDocument document)
        {
            PendingText pending = _service.GetPendingText(document);
            return pending.Text!.Contains("Other object", StringComparison.Ordinal)
                ? pending with { Text = pending.Text.Replace("=Other ", "=Lost ", StringComparison.Ordinal) }
                : pending;
        }
    }

    [Fact]
    public async Task Of_two_that_do_not_go_together_one_is_taken_and_the_others_are_not_touched_by_it()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        ushort[] changed = [0x1000, 0x1001, 0x1017, 0x1018];
        foreach (ushort index in changed)
        {
            source.ObjectDictionary.Objects[index].ParameterName = "Another name";
        }

        TakeOverChange change = TakeOver.Prepare(target, source, DocumentComparison.Compare(target, source), Render);

        change.Refused.Select(e => e.Address).Should().Equal("0x1018");
        change.Indexes.Should().BeEquivalentTo([(ushort)0x1000, (ushort)0x1001, (ushort)0x1017]);

        // Cannot be written once both 0x1000 and 0x1018 have the other name.
        PendingText Render(DeviceDocument document)
            => new[] { 0x1000, 0x1018 }.All(i => document.ObjectDictionary.Objects[(ushort)i].ParameterName == "Another name")
                ? _service.GetPendingText(document) with { Text = null }
                : _service.GetPendingText(document);
    }

    [Fact]
    public async Task Of_a_section_only_the_listed_keys_are_taken_and_the_file_keeps_its_name_and_its_lines()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.FileInfo.FileName = "other.eds";
        source.FileInfo.Description = "Another description";
        source.FileInfo.CreatedBy = "Somebody";
        ComparisonEntry entry = DocumentComparison.Compare(target, source).Single();
        entry = entry with { Attributes = [.. entry.Attributes.Where(a => a.Name != "CreatedBy")] };
        string[] before = target.SourceText!.ReplaceLineEndings("\n").Split('\n');
        (string name, string author) = (target.FileInfo.FileName, target.FileInfo.CreatedBy);

        Prepare(target, source, entry)!.Apply();

        target.FileInfo.Description.Should().Be("Another description");
        (target.FileInfo.FileName, target.FileInfo.CreatedBy).Should().Be((name, author));
        _service.GetPendingText(target).Text!.ReplaceLineEndings("\n").Split('\n').Except(before)
            .Should().Equal("Description=Another description");
        TakeOver.IsOffered(entry with { Attributes = [.. entry.Attributes.Where(a => a.Name == "FileName")] }, source.Format, target.Format).Should().BeFalse();
    }

    [Theory]
    [InlineData("[DeviceComissioning]")]
    [InlineData("[SupportedModules]")]
    [InlineData("[M1ModuleInfo]")]
    [InlineData("[Tool1]")]
    public void What_says_which_node_it_is_and_what_spans_sections_is_not_offered(string section)
        => TakeOver.IsOffered(
            new ComparisonEntry(DifferenceKind.Changed, null, null, section, DifferenceCategory.Value, [new AttributeDifference("Name", "a", "b", DifferenceCategory.Value)]),
            DeviceDescriptionFormat.Dcf,
            DeviceDescriptionFormat.Dcf).Should().BeFalse();

    [Fact]
    public async Task A_configuration_gets_the_value_of_its_node_and_a_device_type_gets_none()
    {
        DeviceDocument type = await OpenAsync("sample-nodeid.eds");
        DeviceDocument node = await OpenAsync("sample-node.dcf");
        node.Commissioning!.NodeId = 5;
        var added = new CanOpenObject
        {
            Index = 0x2F00,
            ParameterName = "COB-ID",
            ObjectType = CanOpenObjectType.Var,
            DataType = CanOpenDataType.Unsigned32,
            AccessType = AccessType.ReadWrite,
            DefaultValue = "$NODEID+0x180",
        };
        ObjectStructure.AddObject(type, added).Apply();

        Prepare(node, type, Entry(node, type, 0x2F00))!.Apply();

        CanOpenObject taken = node.ObjectDictionary.Objects[0x2F00];
        taken.Should().NotBeSameAs(added);
        taken.DefaultValue.Should().Be("$NODEID+0x180");
        taken.ParameterValue.Should().Be("0x185");

        taken.ParameterValue = "0x200";
        ComparisonEntry configured = Entry(node, type, 0x2F00);
        TakeOver.IsOffered(configured, DeviceDescriptionFormat.Dcf, DeviceDescriptionFormat.Eds).Should().BeFalse();
        Prepare(type, node, configured).Should().BeNull();
        Prepare(node, type, configured)!.Apply();
        node.ObjectDictionary.Objects[0x2F00].ParameterValue.Should().Be("0x185");

        ObjectStructure.RemoveObject(type, 0x2F00).Apply();
        Prepare(type, node, Entry(node, type, 0x2F00))!.Apply();
        type.ObjectDictionary.Objects[0x2F00].ParameterValue.Should().BeNull();
    }

    // The library makes the elements of a compact array up from the array, so they change with it.
    [Fact]
    public async Task The_elements_of_a_compact_array_follow_what_the_array_says_about_them()
    {
        DeviceDocument target = await OpenAsync("convert-device.eds");
        string text = target.SourceText!;
        int array = text.IndexOf("[1003]", StringComparison.Ordinal);
        int next = text.IndexOf("[1003Name]", StringComparison.Ordinal);
        string section = text[array..next]
            .Replace("DataType=0x0007", "DataType=0x0006", StringComparison.Ordinal)
            .Replace("AccessType=ro", "AccessType=rw", StringComparison.Ordinal)
            .Replace("DefaultValue=0", "DefaultValue=7", StringComparison.Ordinal)
            .Replace("PDOMapping=0", "PDOMapping=1", StringComparison.Ordinal);
        string other = text[..array] + section + text[next..];
        DeviceDocument source = FormatConversion.Read(other, target.FileName, target.Format);
        CanOpenObject original = target.ObjectDictionary.Objects[0x1003];

        TakeOverChange change = Prepare(target, source, Entry(target, source, 0x1003))!;
        change.Apply();

        DocumentComparison.Compare(target, source).Should().BeEmpty();
        CanOpenObject taken = target.ObjectDictionary.Objects[0x1003];
        taken.SubObjects[2].ParameterName.Should().Be("Second error");
        original.SubObjects[2].DataType.Should().Be(CanOpenDataType.Unsigned32);
        change.Revert();
        target.ObjectDictionary.Objects[0x1003].Should().BeSameAs(original);
    }

    // What a save lost before is not held against the change, unless the change is what gets lost.
    [Fact]
    public async Task An_attribute_that_a_save_loses_is_refused_even_when_it_was_lost_before()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        target.ObjectDictionary.Objects[0x1018].DefaultValue = "1";
        source.ObjectDictionary.Objects[0x1018].DefaultValue = "2";

        Prepare(target, source, Entry(target, source, 0x1018)).Should().BeNull();

        source.ObjectDictionary.Objects[0x1018].DefaultValue = "1";
        source.ObjectDictionary.Objects[0x1018].ParameterName = "Another name";
        Prepare(target, source, Entry(target, source, 0x1018)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_value_that_is_there_already_is_not_taken_over_again()
    {
        DeviceDocument node = await OpenAsync("sample-node.dcf");
        DeviceDocument type = await OpenAsync("sample-device.eds");
        node.Commissioning!.NodeId = 5;
        type.ObjectDictionary.Objects[0x1017].DefaultValue = "$NODEID+1";

        // With another data type the value of the node is not recognised as this default.
        node.ObjectDictionary.Objects[0x1017].DataType = CanOpenDataType.Real32;
        node.ObjectDictionary.Objects[0x1017].ParameterValue = "9";
        ComparisonEntry entry = Entry(node, type, 0x1017);
        entry = entry with { Attributes = [.. entry.Attributes.Where(a => a.Name == "ParameterValue")] };

        Prepare(node, type, entry)!.Apply();

        node.ObjectDictionary.Objects[0x1017].ParameterValue.Should().Be("0x6");
        Differs(node, type, 0x1017).Should().BeTrue();
        Prepare(node, type, entry).Should().BeNull();
    }

    [Fact]
    public async Task A_sub_object_brings_the_count_and_sub_index_0_along()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        CanOpenObject identity = target.ObjectDictionary.Objects[0x1018];
        byte highest = identity.SubObjects.Keys.Max();
        byte? count = identity.SubNumber;
        ObjectStructure.RemoveSubObject(target, identity, highest).Apply();

        Prepare(target, source, Entry(target, source, 0x1018, highest))!.Apply();

        target.ObjectDictionary.Objects[0x1018].SubNumber.Should().Be(count);
        DocumentComparison.Compare(target, source).Should().BeEmpty();
    }

    [Fact]
    public async Task What_a_save_would_not_keep_is_refused()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1018].DefaultValue = "5"; // The library writes none for a RECORD.
        ComparisonEntry entry = Entry(target, source, 0x1018);

        Prepare(target, source, entry).Should().BeNull();

        target.ObjectDictionary.Objects[0x1018].DefaultValue.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task A_difference_that_is_gone_is_not_made_again()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        ObjectStructure.RemoveObject(target, 0x1017).Apply();
        ComparisonEntry entry = Entry(target, source, 0x1017);
        Prepare(target, source, entry)!.Apply();

        Prepare(target, source, entry).Should().BeNull();
        Differs(target, source, 0x1017).Should().BeFalse();
    }

    [Fact]
    public async Task An_entry_the_library_does_not_interpret_is_taken_over_and_removed()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1017].RemainingEntries["VendorKey"] = "7";

        Prepare(target, source, Entry(target, source, 0x1017))!.Apply();
        target.ObjectDictionary.Objects[0x1017].RemainingEntries.Should().Contain("VendorKey", "7");

        source.ObjectDictionary.Objects[0x1017].RemainingEntries.Clear();
        Prepare(target, source, Entry(target, source, 0x1017))!.Apply();
        target.ObjectDictionary.Objects[0x1017].RemainingEntries.Should().BeEmpty();
    }

    // Without the key an object may be mapped into an SRDO, with a 0 it must not.
    [Theory]
    [InlineData(null, null, false)]
    [InlineData(null, "0", false)]
    [InlineData(null, "1", false)]
    [InlineData("0", null, false)]
    [InlineData("0", "0", false)]
    [InlineData("0", "1", false)]
    [InlineData("1", null, false)]
    [InlineData("1", "0", false)]
    [InlineData("1", "1", false)]
    [InlineData(null, null, true)]
    [InlineData(null, "0", true)]
    [InlineData(null, "1", true)]
    [InlineData("0", null, true)]
    [InlineData("0", "0", true)]
    [InlineData("0", "1", true)]
    [InlineData("1", null, true)]
    [InlineData("1", "0", true)]
    [InlineData("1", "1", true)]
    public async Task Whether_SRDOMapping_is_stated_is_compared_and_taken_over(string? from, string? to, bool isSub)
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            DeviceDocument target = await OpenWithFlagAsync(folder, "target.eds", from, isSub), source = await OpenWithFlagAsync(folder, "source.eds", to, isSub);
            ComparisonEntry[] entries = [.. DocumentComparison.Compare(target, source).Where(e => e.Index == 0x1018)];
            entries.Should().HaveCount(from == to ? 0 : 1);
            if (from == to)
            {
                return;
            }

            Prepare(target, source, entries[0])!.Apply();
            DocumentComparison.Compare(target, source).Should().NotContain(e => e.Index == 0x1018);
            await _service.SaveAsync(target, Path.Join(folder, "saved.eds"), Token);
            DeviceDocument saved = await _service.OpenAsync(Path.Join(folder, "saved.eds"), Token);

            CanOpenObject item = saved.ObjectDictionary.Objects[0x1018];
            (isSub ? (item.SubObjects[1].SrdoMappingSpecified, item.SubObjects[1].SrdoMapping) : (item.SrdoMappingSpecified, item.SrdoMapping))
                .Should().Be((to is not null, to == "1"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private async Task<DeviceDocument> OpenWithFlagAsync(string folder, string name, string? flag, bool isSub)
    {
        string path = Path.Join(folder, name), section = isSub ? "[1018sub1]" : "[1018]";
        string text = await File.ReadAllTextAsync(TestFiles.PathOf("sample-device.eds"), Token);
        text.Should().Contain(section);
        await File.WriteAllTextAsync(path, flag is null ? text : text.Replace(section, $"{section}{Environment.NewLine}SRDOMapping={flag}", StringComparison.Ordinal), Token);
        return await _service.OpenAsync(path, Token);
    }
}
