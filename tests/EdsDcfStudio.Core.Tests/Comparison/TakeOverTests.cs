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

    private StructureChange? Prepare(DeviceDocument target, DeviceDocument source, ComparisonEntry entry)
        => TakeOver.Prepare(target, source, entry, _service.GetPendingText);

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
        Stack<StructureChange> made = [];

        foreach (ComparisonEntry entry in DocumentComparison.Compare(target, source).Where(e => TakeOver.IsOffered(e, source.Format, target.Format)))
        {
            string before = FormatConversion.WriteCanonical(target);
            StructureChange? change = Prepare(target, source, entry);
            FormatConversion.WriteCanonical(target).Should().Be(before, "preparing changes nothing");
            if (change is null)
            {
                TestContext.Current.TestOutputHelper?.WriteLine($"refused: {entry.Kind} {entry.Address} {string.Join(", ", entry.Attributes)}");
                continue;
            }

            change.Apply();
            made.Push(change);
            DocumentComparison.Compare(target, source)
                .Where(e => e.Index == entry.Index && e.SubIndex == entry.SubIndex)
                .SelectMany(e => e.Attributes.Select(a => a.Name).DefaultIfEmpty("all"))
                .Should().BeSubsetOf(["ParameterValue"], entry.Address);
        }

        made.Should().NotBeEmpty();
        _service.GetPendingText(target).Error.Should().BeNull();
        while (made.TryPop(out StructureChange? change))
        {
            change.Revert();
        }

        _service.GetPendingText(target).Text.Should().Be(original);
        FormatConversion.WriteCanonical(source).Should().Be(untouched);
    }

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
}
