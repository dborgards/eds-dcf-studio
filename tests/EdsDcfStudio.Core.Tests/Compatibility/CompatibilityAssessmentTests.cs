using EdsDcfNet;
using EdsDcfNet.Compatibility;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Compatibility;

public sealed class CompatibilityAssessmentTests
{
    private readonly DeviceDocumentService _service = new();

    private static DeviceDocument Eds(Action<ElectronicDataSheet>? change = null)
    {
        string text = File.ReadAllText(TestFiles.SampleEds);
        ElectronicDataSheet model = CanOpenFile.Eds.ReadString(text);
        change?.Invoke(model);
        return DeviceDocument.ForDataSheet("a.eds", DeviceDescriptionFormat.Eds, model, text);
    }

    private static DeviceDocument Dcf(Action<DeviceConfigurationFile>? change = null)
    {
        string text = File.ReadAllText(TestFiles.SampleDcf);
        DeviceConfigurationFile model = CanOpenFile.Dcf.ReadString(text);
        change?.Invoke(model);
        return DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, model, text);
    }

    private static DeviceDocument Xdd(Action<ElectronicDataSheet>? change = null)
    {
        ElectronicDataSheet model = CanOpenFile.Eds.ReadFile(TestFiles.SampleEds);
        change?.Invoke(model);
        string text = CanOpenFile.Xdd.WriteToString(model);
        return DeviceDocument.ForDataSheet("a.xdd", DeviceDescriptionFormat.Xdd, CanOpenFile.Xdd.ReadString(text), text);
    }

    // "0x1017 DefaultValue CMP016", one line for each attribute, in the order they are shown.
    private static string[] Rate(DeviceDocument left, DeviceDocument right)
    {
        CompatibilityAssessment assessment = CompatibilityAssessment.Create(left, right);
        return
        [
            .. assessment.Sort(DocumentComparison.Compare(left, right)).SelectMany(e => e.Attributes.Count == 0
                ? [$"{e.Address} {e.Kind} {Codes(e, null)}"]
                : e.Attributes.Select(a => $"{e.Address}{(e.Index is null ? e.Name : "")} {a.Name} {Codes(e, a)}")),
        ];

        string Codes(ComparisonEntry entry, AttributeDifference? attribute) => string.Join('+', assessment.RulesFor(entry, attribute).Select(r => r.Id));
    }

    private static void ChangeEverything(ElectronicDataSheet device)
    {
        DeviceInfo info = device.DeviceInfo;
        info.VendorName += "x";
        info.VendorNumber++;
        info.ProductNumber++;
        info.RevisionNumber++;
        info.OrderCode += "x";
        info.NrOfRxPdo++;
        info.Granularity = (byte)(info.Granularity == 8 ? 1 : 8);
        info.SimpleBootUpMaster = !info.SimpleBootUpMaster;
        info.SimpleBootUpSlave = !info.SimpleBootUpSlave;
        info.LssSupported = !info.LssSupported;
        info.GroupMessaging = !info.GroupMessaging;
        info.SupportedBaudRates.BaudRate250 = !info.SupportedBaudRates.BaudRate250;
        info.SupportedBaudRates.BaudRate1000 = !info.SupportedBaudRates.BaudRate1000;
        CanOpenObject heartbeat = device.ObjectDictionary.Objects[0x1017];
        heartbeat.DefaultValue = "777";
        heartbeat.HighLimit = "1000";
        heartbeat.AccessType = AccessType.ReadOnly;
        heartbeat.ParameterName += "x";
    }

    [Fact]
    public async Task A_change_is_rated_for_the_node_that_uses_the_device()
    {
        DeviceDocument left = await _service.OpenAsync(TestFiles.PathOf("valve-1.0.eds"), TestContext.Current.CancellationToken);
        DeviceDocument right = await _service.OpenAsync(TestFiles.PathOf("valve-2.0.eds"), TestContext.Current.CancellationToken);
        DeviceDocument machine = await _service.OpenAsync(TestFiles.PathOf("machine-4711.dcf"), TestContext.Current.CancellationToken);

        CompatibilityAssessment assessment = CompatibilityAssessment.CreateFor(left, right, machine);

        IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(left, right);
        Codes(0x2000).Should().Contain("CMP034", "the machine has its own maximum pressure");
        Codes(0x2001).Should().Contain("CMP036", "the machine has the old default");
        Codes(0x2002).Should().Contain("CMP031", "the machine has a value above the new limit");
        Codes(0x2005).Should().Equal("CMP030");

        string[] Codes(ushort index)
        {
            ComparisonEntry entry = entries.Single(e => e.Index == index);
            return entry.Attributes.Count == 0
                ? [.. assessment.RulesFor(entry, null).Select(r => r.Id)]
                : [.. entry.Attributes.SelectMany(a => assessment.RulesFor(entry, a)).Select(r => r.Id)];
        }
    }

    [Fact]
    public void A_dummy_of_an_XDD_is_rated_for_the_node_too()
    {
        DeviceDocument left = Xdd(d => d.ObjectDictionary.DummyUsage[5] = true), right = Xdd(d => d.ObjectDictionary.DummyUsage[5] = false);

        CompatibilityAssessment assessment = CompatibilityAssessment.CreateFor(left, right, Dcf());

        DocumentComparison.Compare(left, right).SelectMany(e => e.Attributes.SelectMany(a => assessment.RulesFor(e, a))).Select(r => r.Id).Should().Contain("CMP035");
    }

    [Fact]
    public void Rating_for_a_node_needs_two_devices_and_a_configuration()
    {
        foreach ((DeviceDocument left, DeviceDocument right, DeviceDocument node) in new[] { (Dcf(), Eds(), Dcf()), (Eds(), Dcf(), Dcf()), (Eds(), Eds(), Eds()) })
        {
            ((Action)(() => CompatibilityAssessment.CreateFor(left, right, node))).Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void Objects_are_rated_with_the_most_severe_first()
    {
        Rate(Eds(), Eds(d =>
        {
            d.ObjectDictionary.Objects[0x1017].DefaultValue = "777";
            d.ObjectDictionary.Objects[0x1000].ParameterName = "Type";
            d.ObjectDictionary.Objects[0x3000] = new CanOpenObject { Index = 0x3000, ParameterName = "New", DataType = CanOpenDataType.Unsigned8 };
            d.ObjectDictionary.Objects.Remove(0x2000);
            d.ObjectDictionary.ManufacturerObjects.Remove(0x2000);
        })).Should().Equal("0x2000 Removed CMP001", "0x1017 DefaultValue CMP016", "0x3000 Added CMP022", "0x1000 ParameterName CMP028");
    }

    [Fact]
    public void An_attribute_can_have_several_ratings()
    {
        CanOpenObject Mapped(AccessType access) => new() { Index = 0x3000, ParameterName = "V", DataType = CanOpenDataType.Unsigned8, AccessType = access, PdoMapping = true };

        Rate(Eds(d => d.ObjectDictionary.Objects[0x3000] = Mapped(AccessType.ReadWrite)), Eds(d => d.ObjectDictionary.Objects[0x3000] = Mapped(AccessType.ReadWriteInput)))
            .Should().ContainSingle(line => line.StartsWith("0x3000 AccessType", StringComparison.Ordinal)).Which.Should().StartWith("0x3000 AccessType CMP00");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Every_change_of_the_device_has_its_own_rating_in_every_syntax(bool leftXml, bool rightXml)
    {
        string[] rated = Rate(leftXml ? Xdd() : Eds(), rightXml ? Xdd(ChangeEverything) : Eds(ChangeEverything));

        rated.Should().Contain(l => l.Contains("CMP011")).And.Contain(l => l.Contains("CMP006")).And.Contain(l => l.Contains("CMP009"));
        // The default baud rate of XML has no key in an EDS and no rule.
        rated.Where(l => !l.Contains("FileInfo", StringComparison.Ordinal) && !l.Contains("baudRate @defaultValue", StringComparison.Ordinal)).Should().NotContain(l => l.EndsWith("CMP000", StringComparison.Ordinal));
    }

    [Fact]
    public void Nothing_the_rules_find_is_missing_in_the_comparison()
    {
        DeviceDocument left = Eds();
        DeviceDocument right = Eds(ChangeEverything);
        string[] shown = [.. DocumentComparison.Compare(left, right).SelectMany(e => e.Attributes.Select(a => $"{e.Address} {a.Name}".ToUpperInvariant()))];

        CanOpenCompatibility.Compare(left.DataSheet!, right.DataSheet!, TestContext.Current.CancellationToken)
            .Select(f => $"{f.Address} {f.Attribute}".ToUpperInvariant()).Should().BeSubsetOf(shown);
    }

    [Fact]
    public void Configured_values_count_between_two_configurations_only()
    {
        void Configure(DeviceConfigurationFile d) => d.ObjectDictionary.Objects[0x1017].ParameterValue = "4321";

        Rate(Dcf(), Dcf(Configure)).Should().ContainSingle().Which.Should().StartWith("0x1017 ParameterValue CMP01");

        Rate(Eds(), Dcf(Configure)).Should().Contain(l => l.StartsWith("0x1017 ParameterValue", StringComparison.Ordinal) && l.EndsWith("CMP017", StringComparison.Ordinal));
        Rate(Dcf(Configure), Eds()).Should().Contain(l => l.StartsWith("0x1017 ParameterValue", StringComparison.Ordinal) && l.EndsWith("CMP017", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("NodeID=5", "0x85", "CMP029")]
    [InlineData("NodeID=5", "0x86", "CMP015")]
    [InlineData("NodeID=1", "0x81", "CMP029")]
    [InlineData("NodeName=N", "0x81", "CMP015")] // the reader takes 1, the file does not say it
    public void A_formula_counts_for_the_node_both_files_state(string entry, string cobId, string code)
    {
        Rate(Read("$NODEID+0x80"), Read(cobId)).Should().Equal($"0x1014 ParameterValue {code}");

        DeviceDocument Read(string value)
        {
            string text = $"[DeviceInfo]\nVendorName=V\n[DeviceComissioning]\n{entry}\n[OptionalObjects]\nSupportedObjects=1\n1=0x1014\n"
                + $"[1014]\nParameterName=EMCY\nObjectType=7\nDataType=7\nAccessType=rw\nParameterValue={value}\n";
            return DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, CanOpenFile.Dcf.ReadString(text), text);
        }
    }

    [Fact]
    public void A_formula_counts_for_a_node_that_is_not_saved_yet()
    {
        Rate(Edited("$NODEID+0x80"), Edited("0x85")).Should().Equal("0x1014 ParameterValue CMP029");

        static DeviceDocument Edited(string cobId)
        {
            string text = "[DeviceInfo]\nVendorName=V\n[DeviceComissioning]\nNodeName=N\n[OptionalObjects]\nSupportedObjects=1\n1=0x1014\n"
                + $"[1014]\nParameterName=EMCY\nObjectType=7\nDataType=7\nAccessType=rw\nParameterValue={cobId}\n";
            DeviceConfigurationFile model = CanOpenFile.Dcf.ReadString(text);
            model.DeviceCommissioning.NodeId = 5;
            return DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, model, text);
        }
    }

    [Theory]
    [InlineData(1, "0x81")]
    [InlineData(5, "0x85")]
    public void A_formula_counts_for_the_node_of_a_new_document_and_of_an_XDC(byte nodeId, string value)
    {
        Rate(New("$NODEID+0x80"), New(value)).Should().Equal("0x1014 ParameterValue CMP029");
        Rate(Xdc("$NODEID+0x80"), Xdc(value)).Should().Equal("0x1014 ParameterValue CMP029");

        DeviceConfigurationFile Model(string cobId)
        {
            DeviceConfigurationFile model = CanOpenFile.Dcf.ReadFile(TestFiles.SampleDcf);
            model.DeviceCommissioning.NodeId = nodeId;
            model.ObjectDictionary.OptionalObjects.Add(0x1014);
            model.ObjectDictionary.Objects[0x1014] = new CanOpenObject
            {
                Index = 0x1014,
                ParameterName = "COB-ID EMCY",
                ObjectType = 7,
                DataType = 7,
                AccessType = AccessType.ReadWrite,
                ParameterValue = cobId,
            };
            return model;
        }

        DeviceDocument New(string cobId) => DeviceDocument.ForNewConfiguration("a.dcf", Model(cobId));

        DeviceDocument Xdc(string cobId)
        {
            string text = CanOpenFile.Xdc.WriteToString(Model(cobId));
            return DeviceDocument.ForConfiguration("a.xdc", DeviceDescriptionFormat.Xdc, CanOpenFile.Xdc.ReadString(text), text);
        }
    }

    [Fact]
    public void What_no_rule_covers_is_to_be_looked_at_and_text_is_editorial()
    {
        CompatibilityAssessment assessment = CompatibilityAssessment.Create(Eds(), Eds());

        Code(Changed(null, "X", DifferenceCategory.Value)).Should().Be("CMP000");
        Code(Changed(null, "@X", DifferenceCategory.Description)).Should().Be("CMP028");
        Code(Changed(0x2000, "Vendor", DifferenceCategory.Value)).Should().Be("CMP000");
        Code(Changed(0x2000, "DataType", DifferenceCategory.Structure)).Should().Be("CMP029");
        Code(Changed(0x2000, "ParameterValue", DifferenceCategory.Value)).Should().Be("CMP017");
        Code(Changed(0x2000, AttributeDifference.ObjectList, DifferenceCategory.Structure)).Should().Be("CMP000");
        Code(new ComparisonEntry(DifferenceKind.Added, null, null, "[Tools]", DifferenceCategory.Structure, [])).Should().Be("CMP000");
        Code(new ComparisonEntry(DifferenceKind.Added, null, null, "[Comments]", DifferenceCategory.Description, [])).Should().Be("CMP028");

        static ComparisonEntry Changed(ushort? index, string name, DifferenceCategory category)
            => new(DifferenceKind.Changed, index, null, "X", category, [new AttributeDifference(name, "1", "2", category)]);

        string Code(ComparisonEntry entry) => assessment.RulesFor(entry, entry.Attributes.FirstOrDefault()).Should().ContainSingle().Subject.Id;
    }

    [Fact]
    public async Task A_file_and_its_conversion_are_compatible()
    {
        DeviceDocument eds = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        CompatibilityAssessment assessment = CompatibilityAssessment.Create(eds, _service.Convert(eds).Document);

        DocumentComparison.Compare(eds, _service.Convert(eds).Document).Where(e => e.Index is not null || e.Name == "[DeviceInfo]")
            .Should().NotContain(e => assessment.ImpactOf(e) >= CompatibilityImpact.Review);
    }

    [Fact]
    public void The_same_differences_can_have_another_rating()
    {
        // The second entry of the PDO differs; it counts when sub-index 0 says 2.
        DeviceDocument With(string count, string mapped) => Eds(d => d.ObjectDictionary.Objects[0x1A00] = new CanOpenObject
        {
            Index = 0x1A00,
            ParameterName = "Mapping",
            ObjectType = CanOpenObjectType.Record,
            SubObjects =
            {
                [0] = new CanOpenSubObject { SubIndex = 0, ParameterName = "Count", DataType = CanOpenDataType.Unsigned8, DefaultValue = count },
                [1] = new CanOpenSubObject { SubIndex = 1, ParameterName = "1", DataType = CanOpenDataType.Unsigned32, DefaultValue = "0x20000010" },
                [2] = new CanOpenSubObject { SubIndex = 2, ParameterName = "2", DataType = CanOpenDataType.Unsigned32, DefaultValue = mapped },
            },
        });
        IReadOnlyList<ComparisonEntry> changed = DocumentComparison.Compare(With("1", "0x20010010"), With("1", "0x20020010"));
        CompatibilityAssessment unused = CompatibilityAssessment.Create(With("1", "0x20010010"), With("1", "0x20020010"));
        CompatibilityAssessment used = CompatibilityAssessment.Create(With("2", "0x20010010"), With("2", "0x20020010"));
        ComparisonEntry[] added = [new ComparisonEntry(DifferenceKind.Added, 0x3000, null, "New", DifferenceCategory.Structure, [])];

        CompatibilityAssessment.SayTheSame(unused, used, changed).Should().BeFalse();
        CompatibilityAssessment.SayTheSame(used, used, changed).Should().BeTrue();
        CompatibilityAssessment.SayTheSame(unused, used, added).Should().BeTrue();
        CompatibilityAssessment.SayTheSame(null, null, changed).Should().BeTrue();
        CompatibilityAssessment.SayTheSame(null, used, changed).Should().BeFalse();
        CompatibilityAssessment.SayTheSame(used, null, changed).Should().BeFalse();
    }

    [Fact]
    public void An_entry_is_needed()
    {
        CompatibilityAssessment assessment = CompatibilityAssessment.Create(Eds(), Eds());

        ((Action)(() => assessment.RulesFor(null!, null))).Should().Throw<ArgumentNullException>();
        ((Action)(() => assessment.ImpactOf(null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Dummy_entries_and_firmware_versions_of_XML_are_rated()
    {
        DeviceDocument With(string version, params ushort[] dummies) => Xdd(d =>
        {
            d.DeviceInfo.Versions.Add(new DeviceVersion { Type = DeviceVersionType.Firmware, Value = version });
            d.ObjectDictionary.DummyUsage.Clear();
            foreach (ushort dummy in dummies)
            {
                d.ObjectDictionary.DummyUsage[dummy] = true;
            }
        });

        string[] rated = Rate(With("1.1", 5, 6), With("1.2", 6, 7));

        rated.Should().Contain("DeviceIdentity/version version CMP012");
        rated.Where(l => l.Contains("dummy", StringComparison.Ordinal)).Should().Equal(
            "ApplicationLayers/dummyUsage dummy CMP008", "ApplicationLayers/dummyUsage dummy CMP024");
        Rate(Xdd(d => d.ObjectDictionary.DummyUsage[0x1B] = true), Xdd(d => d.ObjectDictionary.DummyUsage[0x1B] = false))
            .Should().Equal("ApplicationLayers/dummyUsage/dummy @entry CMP008");
    }

    [Fact]
    public void A_DCF_without_a_node_ID_has_none_when_it_is_compared_to_an_XDC()
    {
        DeviceDocument dcf = Read("$NODEID+0x80");
        string xdc = CanOpenFile.Xdc.WriteToString(Read("0x81").Configuration!);

        Rate(dcf, DeviceDocument.ForConfiguration("a.xdc", DeviceDescriptionFormat.Xdc, CanOpenFile.Xdc.ReadString(xdc), xdc))
            .Should().Contain("0x1014 ParameterValue CMP015", "the conversion for the comparison states the node-ID 1 the reader assumed");

        static DeviceDocument Read(string value)
        {
            string text = "[DeviceInfo]\nVendorName=V\n[DeviceComissioning]\nNodeName=N\n[OptionalObjects]\nSupportedObjects=1\n1=0x1014\n"
                + $"[1014]\nParameterName=EMCY\nObjectType=7\nDataType=7\nAccessType=rw\nParameterValue={value}\n";
            return DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, CanOpenFile.Dcf.ReadString(text), text);
        }
    }
}
