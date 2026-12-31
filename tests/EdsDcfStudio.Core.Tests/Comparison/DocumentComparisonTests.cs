using System.Globalization;
using System.Reflection;
using System.Text;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Comparison;

public sealed class DocumentComparisonTests
{
    private readonly DeviceDocumentService _service = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeviceDocument Eds(string text) => DeviceDocument.ForDataSheet("a.eds", DeviceDescriptionFormat.Eds, CanOpenFile.Eds.ReadString(text), text);

    private static DeviceDocument Dcf(string text) => DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, CanOpenFile.Dcf.ReadString(text), text);

    private static string SampleText => File.ReadAllText(TestFiles.SampleEds).ReplaceLineEndings("\n");

    private static DeviceDocument Sample(Action<ElectronicDataSheet>? change = null)
    {
        DeviceDocument document = Eds(SampleText);
        change?.Invoke(document.DataSheet!);
        return document;
    }

    private static CanOpenObject Var(ushort index, ushort type, string? value) => new()
    {
        Index = index,
        ParameterName = "Var",
        ObjectType = CanOpenObjectType.Var,
        DataType = type,
        AccessType = AccessType.ReadWrite,
        DefaultValue = value,
    };

    private static void Add(ObjectDictionary dictionary, CanOpenObject entry)
    {
        dictionary.Objects[entry.Index] = entry;
        dictionary.ManufacturerObjects.Add(entry.Index);
    }

    private static IReadOnlyList<ComparisonEntry> WithoutFileInfo(IReadOnlyList<ComparisonEntry> entries)
        => [.. entries.Where(e => e.Name != "[FileInfo]")];

    public static TheoryData<string> AllFiles =>
    [
        .. Directory.EnumerateFiles(Path.Join(AppContext.BaseDirectory, "TestData"), "*.*", SearchOption.AllDirectories)
            .Where(f => DeviceDescriptionFormats.TryFromPath(f, out _) && !f.EndsWith("malformed.xdd", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(Path.Join(AppContext.BaseDirectory, "TestData"), f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    public static TheoryData<string> TemplateIds => [.. DeviceTemplates.All.Select(t => t.Id)];

    [Theory]
    [MemberData(nameof(AllFiles))]
    public async Task A_file_does_not_differ_from_itself(string file)
        => DocumentComparison.Compare(
                await _service.OpenAsync(TestFiles.PathOf(file), Token),
                await _service.OpenAsync(TestFiles.PathOf(file), Token))
            .Should().BeEmpty();

    [Theory]
    [MemberData(nameof(AllFiles))]
    public async Task A_file_and_its_conversion_differ_in_nothing_but_the_file_information(string file)
    {
        DeviceDocument source = await _service.OpenAsync(TestFiles.PathOf(file), Token);
        DeviceDocument converted = _service.Convert(source).Document;

        WithoutFileInfo(DocumentComparison.Compare(source, converted)).Should().BeEmpty();
        WithoutFileInfo(DocumentComparison.Compare(converted, source)).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void An_EDS_and_the_DCF_derived_from_it_differ_in_nothing_but_the_file_information(string template)
    {
        DeviceDocument eds = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == template), new NewDeviceOptions("Vendor", "Device"));
        DeviceDocument dcf = _service.CreateConfiguration(eds, new DcfOptions(5, 250, "Node", 1, "Net"));

        WithoutFileInfo(DocumentComparison.Compare(eds, dcf)).Should().BeEmpty();
        WithoutFileInfo(DocumentComparison.Compare(dcf, eds)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_EDS_with_node_id_expressions_and_its_DCF_differ_only_where_a_value_was_configured()
    {
        DeviceDocument eds = await _service.OpenAsync(TestFiles.PathOf("sample-nodeid.eds"), Token);
        DeviceDocument dcf = _service.CreateConfiguration(eds, new DcfOptions(9, 250));
        CanOpenObject entry = dcf.ObjectDictionary.Objects.Values.First(o => o.DefaultValue?.Contains("$NODEID", StringComparison.Ordinal) == true);
        WithoutFileInfo(DocumentComparison.Compare(eds, dcf)).Should().BeEmpty();

        entry.ParameterValue = "0x7";

        ComparisonEntry difference = WithoutFileInfo(DocumentComparison.Compare(eds, dcf)).Should().ContainSingle().Subject;
        difference.Index.Should().Be(entry.Index);
        difference.Attributes.Should().ContainSingle().Which.Should().Be(new AttributeDifference("ParameterValue", entry.DefaultValue!, "0x7", DifferenceCategory.Value));
        WithoutFileInfo(DocumentComparison.Compare(dcf, eds)).Single().Attributes.Single().Should().Be(new AttributeDifference("ParameterValue", "0x7", entry.DefaultValue!, DifferenceCategory.Value));
    }

    [Fact]
    public void Added_removed_and_changed_objects_are_told_apart()
    {
        DeviceDocument left = Sample(d => Add(d.ObjectDictionary, Var(0x2100, CanOpenDataType.Unsigned8, "1")));
        DeviceDocument right = Sample(d =>
        {
            Add(d.ObjectDictionary, Var(0x2200, CanOpenDataType.Unsigned8, "1"));
            d.ObjectDictionary.Objects[0x1018].SubObjects.Remove(1);
            d.ObjectDictionary.Objects[0x1000].DefaultValue = "0x12345";
        });

        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(left, right);

        entries.Select(e => (e.Kind, e.Index, e.SubIndex)).Should().Equal(
            (DifferenceKind.Changed, (ushort?)0x1000, null),
            (DifferenceKind.Removed, (ushort?)0x1018, (byte?)1),
            (DifferenceKind.Removed, (ushort?)0x2100, null),
            (DifferenceKind.Added, (ushort?)0x2200, null));
    }

    [Fact]
    public void An_object_on_one_side_is_one_entry_that_counts_its_sub_objects()
    {
        DeviceDocument right = Sample();
        int subObjects = right.ObjectDictionary.Objects[0x1018].SubObjects.Count;
        DeviceDocument left = Sample(d =>
        {
            d.ObjectDictionary.Objects.Remove(0x1018);
            d.ObjectDictionary.MandatoryObjects.Remove(0x1018);
        });

        ComparisonEntry entry = DocumentComparison.Compare(left, right).Should().ContainSingle().Subject;

        entry.Kind.Should().Be(DifferenceKind.Added);
        entry.SubObjectCount.Should().Be(subObjects).And.BePositive();
    }

    [Fact]
    public void A_list_that_loses_its_last_object_is_no_difference_of_its_own()
    {
        DeviceDocument right = Sample(d =>
        {
            foreach (ushort index in d.ObjectDictionary.ManufacturerObjects)
            {
                d.ObjectDictionary.Objects.Remove(index);
            }

            d.ObjectDictionary.ManufacturerObjects.Clear();
        });

        DocumentComparison.Compare(Sample(), right).Should().NotBeEmpty().And.OnlyContain(e => e.Index != null && e.Kind == DifferenceKind.Removed);
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned8, "0x1F", "31", true)]
    [InlineData(CanOpenDataType.Unsigned8, "0x1f", "0x001F", true)]
    [InlineData(CanOpenDataType.Unsigned8, "037", "31", true)]
    [InlineData(CanOpenDataType.Integer8, "0xFF", "-1", true)]
    [InlineData(CanOpenDataType.Integer16, "0xFF", "-1", false)]
    [InlineData(CanOpenDataType.Unsigned32, "$NODEID+0x200", "$NODEID + 512", true)]
    [InlineData(CanOpenDataType.Unsigned32, "$NODEID+0x200", "$NODEID+0x201", false)]
    [InlineData(CanOpenDataType.Unsigned32, "$NODEID+0x200", "0x201", false)]
    [InlineData(CanOpenDataType.Real32, "1.0", "1", true)]
    [InlineData(CanOpenDataType.Real32, "1.0", "1.5", false)]
    [InlineData(CanOpenDataType.VisibleString, "10", "0xA", false)]
    [InlineData(CanOpenDataType.Unsigned8, "", null, true)]
    [InlineData(CanOpenDataType.Unsigned8, "0", null, false)]
    [InlineData(CanOpenDataType.Unsigned8, "abc", "abd", false)]
    public void Values_are_compared_by_what_they_mean(ushort type, string? left, string? right, bool equal)
    {
        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(
            Sample(d => Add(d.ObjectDictionary, Var(0x2100, type, left))),
            Sample(d => Add(d.ObjectDictionary, Var(0x2100, type, right))));

        if (equal)
        {
            entries.Should().BeEmpty();
        }
        else
        {
            entries.Should().ContainSingle().Which.Attributes.Should().Equal(
                new AttributeDifference("DefaultValue", left ?? "", right ?? "", DifferenceCategory.Value));
        }
    }

    [Theory]
    [InlineData("0.10", "0.1", true)]
    [InlineData("0.1", "0.2", false)]
    [InlineData("0x3F800000", "0x3FF0000000000000", true)]
    [InlineData("0x3F800000", "0x3FE0000000000000", false)]
    [InlineData("0.5", "0x3FE0000000000000", true)]
    [InlineData("0.1", "0x3FB999999999999A", false)] // The device has the REAL32 next to 0.1.
    [InlineData("abc", "0.1", false)]
    public void Numbers_of_two_precisions_are_compared_as_written_or_as_the_device_has_them(string single, string @double, bool equal)
    {
        ComparedValue.AreEqual(single, CanOpenDataType.Real32, @double, CanOpenDataType.Real64).Should().Be(equal);
        ComparedValue.AreEqual(@double, CanOpenDataType.Real64, single, CanOpenDataType.Real32).Should().Be(equal);
    }

    [Fact]
    public void Order_spelling_and_comments_of_the_file_are_no_differences()
    {
        string text = SampleText;
        string other = "; a comment\n" + text.Replace("0x0007", "0x7", StringComparison.Ordinal).Replace("ParameterName=", "parametername=", StringComparison.Ordinal);
        int device = other.IndexOf("[DeviceInfo]", StringComparison.Ordinal);
        int next = other.IndexOf("\n[", device, StringComparison.Ordinal) + 1;
        other = other[..device] + other[next..] + "\n" + other[device..next];

        DocumentComparison.Compare(Eds(text), Eds(other)).Should().BeEmpty();
    }

    [Fact]
    public void Another_section_is_one_entry_with_its_keys()
    {
        DeviceDocument right = Sample(d =>
        {
            d.DeviceInfo.ProductName = "Another";
            d.DeviceInfo.ProductNumber = 0x99;
            d.DeviceInfo.NrOfRxPdo++;
            d.FileInfo.Description = "Other text";
            d.AdditionalSections["VendorThing"] = new Dictionary<string, string> { ["A"] = "1" };
        });

        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(Sample(), right);

        entries.Select(e => (e.Name, e.Kind)).Should().Equal(
            ("[FileInfo]", DifferenceKind.Changed), ("[DeviceInfo]", DifferenceKind.Changed), ("[VendorThing]", DifferenceKind.Added));
        entries.Should().OnlyContain(e => e.Index == null);
        entries[1].Attributes.Select(a => (a.Name, a.Category)).Should().BeEquivalentTo(
        [
            ("ProductName", DifferenceCategory.Description),
            ("ProductNumber", DifferenceCategory.Value),
            ("NrOfRXPDO", DifferenceCategory.Structure),
        ]);
    }

    [Fact]
    public void An_object_that_changed_its_list_says_so()
    {
        DeviceDocument right = Sample(d =>
        {
            d.ObjectDictionary.MandatoryObjects.Remove(0x1018);
            d.ObjectDictionary.OptionalObjects.Add(0x1018);
        });

        DocumentComparison.Compare(Sample(), right).Should().ContainSingle().Which.Attributes.Should().Equal(
            new AttributeDifference(AttributeDifference.ObjectList, "MandatoryObjects", "OptionalObjects", DifferenceCategory.Structure));
    }

    [Fact]
    public async Task Two_configurations_are_compared_with_their_commissioning_and_configured_values()
    {
        DeviceDocument left = await _service.OpenAsync(TestFiles.SampleDcf, Token);
        DeviceDocument right = await _service.OpenAsync(TestFiles.SampleDcf, Token);
        right.Commissioning!.NodeId = 99;
        CanOpenObject entry = right.ObjectDictionary.Objects.Values.First(o => o.SubObjects.Count == 0);
        entry.ParameterValue = "0x55";

        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(left, right);

        entries.Should().HaveCount(2);
        entries[0].Name.Should().Be("[DeviceComissioning]");
        entries[0].Attributes.Should().ContainSingle(a => a.Name == "NodeID" && a.Right == "99" && a.Category == DifferenceCategory.Value);
        entries[1].Index.Should().Be(entry.Index);
        entries[1].Attributes.Should().ContainSingle(a => a.Name == "ParameterValue" && a.Right == "0x55");
    }

    [Fact]
    public void A_compact_array_and_the_same_array_written_out_are_the_same()
    {
        const string list = "[ManufacturerObjects]\nSupportedObjects=1\n1=0x2000";
        string text = SampleText;
        text.Should().Contain(list);
        text = text.Replace(list, "[ManufacturerObjects]\nSupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal);
        const string head = "\n[2100]\nParameterName=List\nObjectType=0x8\n";
        DeviceDocument compact = Eds(text + head + "DataType=0x0005\nAccessType=rw\nDefaultValue=3\nPDOMapping=0\nCompactSubObj=2\n");
        CanOpenObject expanded = compact.ObjectDictionary.Objects[0x2100];
        var written = new StringBuilder(text + head + "SubNumber=3\n");
        foreach (CanOpenSubObject sub in expanded.SubObjects.Values)
        {
            string access = sub.AccessType == AccessType.Constant ? "const" : sub.AccessType == AccessType.ReadOnly ? "ro" : "rw";
            written.Append(CultureInfo.InvariantCulture, $"[2100sub{sub.SubIndex:X}]\nParameterName={sub.ParameterName}\nObjectType=0x7\nDataType=0x{sub.DataType:X4}\nAccessType={access}\nDefaultValue={sub.DefaultValue}\nPDOMapping=0\n");
        }

        DocumentComparison.Compare(compact, Eds(written.ToString())).Should().BeEmpty();
        DocumentComparison.Compare(Eds(written.ToString()), compact).Should().BeEmpty();
    }

    [Fact]
    public void The_filter_leaves_the_wanted_attributes_and_drops_entries_without_any()
    {
        DeviceDocument right = Sample(d =>
        {
            d.FileInfo.Description = "Other text";
            Add(d.ObjectDictionary, Var(0x2100, CanOpenDataType.Unsigned8, "1"));
            CanOpenObject entry = d.ObjectDictionary.Objects[0x1000];
            entry.DefaultValue = "0x12345";
            entry.ParameterName = "Another name";
            entry.AccessType = AccessType.ReadWrite;
        });
        IReadOnlyList<ComparisonEntry> all = DocumentComparison.Compare(Sample(), right);

        new ComparisonFilter().Apply(all).Should().Equal(all);
        new ComparisonFilter(Structure: false, Descriptions: false).Apply(all)
            .Should().ContainSingle().Which.Attributes.Should().ContainSingle(a => a.Name == "DefaultValue");
        IReadOnlyList<ComparisonEntry> structure = new ComparisonFilter(Values: false, Descriptions: false).Apply(all);
        structure.Select(e => e.Index).Should().Equal(0x1000, 0x2100);
        structure[0].Attributes.Should().ContainSingle(a => a.Name == "AccessType");
        new ComparisonFilter(Descriptions: false).Apply(all).Should().NotContain(e => e.Name == "[FileInfo]");
        new ComparisonFilter(false, false, false).Apply(all).Should().BeEmpty();
    }

    // A property the library adds is either compared or named here with the reason.
    private static readonly string[] NotCompared =
    [
        "Index", "SubIndex", // what entries are paired by
        "SubNumber", "CompactSubObj", "SubObjects", // follow from, or are, the sub-objects
        "SrdoMappingSpecified", // whether the key is there; the value is compared
        "UniqueIdRef", "PdoMappingMode", // XML only
        "RemainingEntries", // a collection; see the test below
        "ObjectLinks", // a collection; see the test below
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_attribute_of_the_library_is_compared(bool ofSubObject)
    {
        Type type = ofSubObject ? typeof(CanOpenSubObject) : typeof(CanOpenObject);
        foreach (PropertyInfo property in type.GetProperties().Where(p => p.CanWrite && !NotCompared.Contains(p.Name)))
        {
            DeviceDocument left = Dcf(File.ReadAllText(TestFiles.SampleDcf));
            DeviceDocument right = Dcf(File.ReadAllText(TestFiles.SampleDcf));
            object target = ofSubObject ? right.ObjectDictionary.Objects[0x1018].SubObjects[1] : right.ObjectDictionary.Objects[0x1000];
            property.SetValue(target, Other(property.PropertyType, property.GetValue(target)));

            DocumentComparison.Compare(left, right).Should().NotBeEmpty($"{type.Name}.{property.Name} differs");
        }

        static object Other(Type type, object? value) => (Nullable.GetUnderlyingType(type) ?? type) switch
        {
            var t when t == typeof(string) => "0x77",
            var t when t == typeof(bool) => !(bool)value!,
            var t when t == typeof(AccessType) => AccessType.WriteOnly,
            var t when t == typeof(byte) => CanOpenObjectType.Domain,
            var t => Convert.ChangeType(3, t, System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    [Fact]
    public void Links_and_keys_the_library_does_not_know_are_compared()
    {
        DeviceDocument right = Sample(d =>
        {
            d.ObjectDictionary.Objects[0x1000].ObjectLinks.Add(0x1001);
            d.ObjectDictionary.Objects[0x1001].RemainingEntries["VendorKey"] = "x";
        });

        DocumentComparison.Compare(Sample(), right).SelectMany(e => e.Attributes).Should().Equal(
            new AttributeDifference("ObjectLinks", "", "0x1001", DifferenceCategory.Structure),
            new AttributeDifference("VendorKey", "", "x", DifferenceCategory.Structure));
    }

    [Fact]
    public async Task Two_XDD_are_compared_element_by_element_beside_their_objects()
    {
        DeviceDocument left = await _service.OpenAsync(TestFiles.PathOf("convert-device.xdd"), Token);
        DeviceDocument right = await _service.OpenAsync(TestFiles.PathOf("convert-device.xdd"), Token);
        right.DeviceInfo.VendorName = "Someone else";
        right.ObjectDictionary.Objects.Values.First().ParameterName = "Renamed";
        right.ObjectDictionary.Objects.Remove(right.ObjectDictionary.Objects.Keys.Max());

        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(left, right);

        entries.Where(e => e.Index is null).Should().ContainSingle()
            .Which.Attributes.Should().ContainSingle(a => a.Right == "Someone else" && a.Category == DifferenceCategory.Description);
        entries.Where(e => e.Index is not null).Select(e => e.Kind).Should().Equal(DifferenceKind.Changed, DifferenceKind.Removed);
    }

    [Theory]
    [InlineData("DataType=0x0007", "")]
    [InlineData("AccessType=ro", "AccessType=nonsense")]
    [InlineData("DefaultValue=", "DefaultValue=zz")]
    [InlineData("VendorName=", "VendorNameX=")]
    [InlineData("SubNumber=", "SubNumber=0x7F;")]
    public void A_flawed_file_can_be_compared(string from, string to)
    {
        DeviceDocument flawed = Eds(SampleText.Replace(from, to, StringComparison.Ordinal));

        FluentActions.Invoking(() => DocumentComparison.Compare(Sample(), flawed)).Should().NotThrow();
        FluentActions.Invoking(() => DocumentComparison.Compare(flawed, _service.Convert(Sample()).Document)).Should().NotThrow();
    }
}
