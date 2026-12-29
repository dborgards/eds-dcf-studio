using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>Changing the object type and the data type: what follows, what is refused, and taking it back.</summary>
public sealed class ObjectRetypingTests
{
    private static async Task<DeviceDocument> Open(string file = "lf.eds")
        => await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);

    private static CanOpenObject Object(DeviceDocument document, ushort index) => document.ObjectDictionary.Objects[index];

    private static CanOpenSubObject Sub(byte subIndex, ushort dataType, string? defaultValue = null) => new()
    {
        SubIndex = subIndex,
        ParameterName = $"Element {subIndex}",
        ObjectType = CanOpenObjectType.Var,
        DataType = dataType,
        AccessType = AccessType.ReadWrite,
        DefaultValue = defaultValue,
    };

    private static CanOpenObject Add(DeviceDocument document, byte objectType, params CanOpenSubObject[] elements)
    {
        CanOpenObject added = ObjectStructure.CreateObject(0x2100, "Added", objectType, CanOpenDataType.Unsigned32);
        foreach (CanOpenSubObject element in elements)
        {
            added.SubObjects.Add(element.SubIndex, element);
        }

        ObjectStructure.AddObject(document, added).Apply();
        return added;
    }

    // Everything the dictionary says, and which instances it says it with.
    private static (CanOpenObject Object, string Lists, CanOpenSubObject[] Subs, byte? SubNumber) State(DeviceDocument document, ushort index)
    {
        ObjectDictionary dictionary = document.ObjectDictionary;
        CanOpenObject target = dictionary.Objects[index];
        string lists = string.Join('|', new[] { dictionary.MandatoryObjects, dictionary.OptionalObjects, dictionary.ManufacturerObjects }
            .Select(l => string.Join(',', l)));
        return (target, lists, [.. target.SubObjects.Values], target.SubNumber);
    }

    private static string Written(DeviceDocument document)
        => document.DataSheet is { } sheet
            ? CanOpenFile.Eds.WriteToString(sheet)
            : CanOpenFile.Dcf.WriteToString(document.Configuration!);

    private static void RevertRestores(DeviceDocument document, StructureChange change)
    {
        CanOpenObject original = Object(document, change.Index);
        (CanOpenObject Object, string Lists, CanOpenSubObject[] Subs, byte? SubNumber) before = State(document, change.Index);
        string written = Written(document);

        change.Apply();
        CanOpenObject changed = Object(document, change.Index);
        changed.Should().NotBeSameAs(original);
        State(document, change.Index).Lists.Should().Be(before.Lists);
        change.Revert();

        (CanOpenObject Object, string Lists, CanOpenSubObject[] Subs, byte? SubNumber) after = State(document, change.Index);
        after.Object.Should().BeSameAs(before.Object);
        after.Subs.Should().Equal(before.Subs);
        after.Lists.Should().Be(before.Lists);
        after.SubNumber.Should().Be(before.SubNumber);
        Written(document).Should().Be(written);

        // Made again it is the same object as before.
        change.Apply();
        Object(document, change.Index).Should().BeSameAs(changed);
    }

    [Theory]
    [InlineData(CanOpenObjectType.Array)]
    [InlineData(CanOpenObjectType.Record)]
    public async Task A_VAR_becomes_the_element_of_an_ARRAY_or_RECORD(byte type)
    {
        DeviceDocument document = await Open("lf.dcf");
        Object(document, 0x2000).ParameterValue = "7";
        Object(document, 0x2000).ObjFlags = 1;
        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2000, type));

        CanOpenObject changed = Object(document, 0x2000);

        changed.ObjectType.Should().Be(type);
        changed.ParameterName.Should().Be("Valve Setpoint");
        changed.DataType.Should().BeNull();
        changed.DefaultValue.Should().BeNull();
        changed.LowLimit.Should().BeNull();
        changed.HighLimit.Should().BeNull();
        changed.ParameterValue.Should().BeNull();
        changed.PdoMapping.Should().BeFalse();
        changed.SubNumber.Should().Be(2);
        changed.SubObjects.Keys.Should().Equal((byte)0, (byte)1);
        changed.SubObjects[0].Should().BeEquivalentTo(
            ObjectStructure.CreateObject(0x2000, "x", type, 0).SubObjects[0],
            o => o.Excluding(s => s.DefaultValue));
        changed.SubObjects[0].DefaultValue.Should().Be("1");
        CanOpenSubObject element = changed.SubObjects[1];
        element.ParameterName.Should().Be("Valve Setpoint");
        element.DataType.Should().Be(CanOpenDataType.Integer16);
        element.AccessType.Should().Be(AccessType.ReadWriteOutput);
        element.DefaultValue.Should().Be("0");
        element.LowLimit.Should().Be("-1000");
        element.HighLimit.Should().Be("1000");
        element.ParameterValue.Should().Be("7");
        element.PdoMapping.Should().BeTrue();
        element.ObjFlags.Should().Be(1);
    }

    [Theory]
    [InlineData(CanOpenObjectType.Array)]
    [InlineData(CanOpenObjectType.Record)]
    public async Task The_element_becomes_the_VAR(byte type)
    {
        DeviceDocument document = await Open("lf.dcf");
        CanOpenSubObject element = Sub(3, CanOpenDataType.Integer8, "-1");
        element.LowLimit = "-5";
        element.HighLimit = "5";
        element.ParameterValue = "2";
        element.PdoMapping = true;
        element.AccessType = AccessType.ReadOnly;
        element.Denotation = "Valve 3";
        element.UniqueIdRef = "UID_3";
        Add(document, type, element);
        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var));

        CanOpenObject changed = Object(document, 0x2100);

        changed.ObjectType.Should().Be(CanOpenObjectType.Var);
        changed.ParameterName.Should().Be("Added");
        changed.DataType.Should().Be(CanOpenDataType.Integer8);
        changed.AccessType.Should().Be(AccessType.ReadOnly);
        changed.DefaultValue.Should().Be("-1");
        changed.LowLimit.Should().Be("-5");
        changed.HighLimit.Should().Be("5");
        changed.ParameterValue.Should().Be("2");
        changed.PdoMapping.Should().BeTrue();
        changed.Denotation.Should().Be("Valve 3", "what only the element says is kept");
        changed.UniqueIdRef.Should().Be("UID_3");
        changed.SubNumber.Should().BeNull();
        changed.SubObjects.Should().BeEmpty();
    }

    [Fact]
    public async Task The_denotation_of_the_object_wins_over_the_element_s_and_a_VAR_without_a_name_is_not_converted()
    {
        DeviceDocument document = await Open("lf.dcf");
        CanOpenSubObject element = Sub(1, CanOpenDataType.Integer8);
        element.Denotation = "Element";
        Add(document, CanOpenObjectType.Record, element).Denotation = "Object";

        ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var).Apply();

        Object(document, 0x2100).Denotation.Should().Be("Object");

        Object(document, 0x2000).ParameterName = " ";
        ObjectRetyping.ObjectTypeChoices(document, Object(document, 0x2000)).Should().Equal(
            [CanOpenObjectType.Var, CanOpenObjectType.Domain], "a new ARRAY or RECORD needs a name");
    }

    [Theory]
    [InlineData(CanOpenObjectType.Array)]
    [InlineData(CanOpenObjectType.Record)]
    public async Task Without_an_element_the_VAR_is_an_UNSIGNED32(byte type)
    {
        DeviceDocument document = await Open();
        Add(document, type);
        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var));

        CanOpenObject changed = Object(document, 0x2100);

        changed.DataType.Should().Be(CanOpenDataType.Unsigned32);
        changed.AccessType.Should().Be(AccessType.ReadWrite);
        changed.DefaultValue.Should().BeNull();
        changed.PdoMapping.Should().BeFalse();
        changed.SubObjects.Should().BeEmpty();
    }

    [Fact]
    public async Task ARRAY_and_RECORD_change_into_each_other_with_their_sub_objects()
    {
        DeviceDocument document = await Open();
        CanOpenObject original = Object(document, 0x1018);
        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x1018, CanOpenObjectType.Array));

        CanOpenObject array = Object(document, 0x1018);
        array.ObjectType.Should().Be(CanOpenObjectType.Array);
        array.SubNumber.Should().Be(3);
        array.SubObjects.Values.Should().Equal(original.SubObjects.Values);

        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x1018, CanOpenObjectType.Record));
        Object(document, 0x1018).ObjectType.Should().Be(CanOpenObjectType.Record);
    }

    [Fact]
    public async Task The_offered_object_types_follow_the_sub_objects()
    {
        DeviceDocument document = await Open();

        Choices(0x2000).Should().Equal(CanOpenObjectType.Var, CanOpenObjectType.Array, CanOpenObjectType.Record, CanOpenObjectType.Domain);

        // Elements of one data type: ARRAY.
        Choices(0x1018).Should().Equal(CanOpenObjectType.Var, CanOpenObjectType.Array, CanOpenObjectType.Record);

        Object(document, 0x1018).SubObjects[2].DataType = CanOpenDataType.Unsigned16;
        Choices(0x1018).Should().Equal([CanOpenObjectType.Var, CanOpenObjectType.Record], "a RECORD of different data types becomes no ARRAY");

        Object(document, 0x2000).ObjectType = CanOpenObjectType.Domain;
        Choices(0x2000).Should().Equal(CanOpenObjectType.Var, CanOpenObjectType.Domain);

        IReadOnlyList<byte> Choices(ushort index) => ObjectRetyping.ObjectTypeChoices(document, Object(document, index));
    }

    [Theory]
    [InlineData(CanOpenObjectType.Array)]
    [InlineData(CanOpenObjectType.Record)]
    public async Task Of_several_elements_the_VAR_keeps_the_lowest(byte type)
    {
        DeviceDocument document = await Open();
        Add(document, type, Sub(3, CanOpenDataType.Integer8, "3"), Sub(2, CanOpenDataType.Integer16, "2"), Sub(0xFF, CanOpenDataType.Unsigned32));
        ObjectRetyping.ElementKeptByVar(Object(document, 0x2100)).Should().Be(2);

        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var));

        CanOpenObject variable = Object(document, 0x2100);
        variable.SubObjects.Should().BeEmpty();
        variable.SubNumber.Should().BeNull();
        variable.DataType.Should().Be(CanOpenDataType.Integer16);
        variable.DefaultValue.Should().Be("2");
    }

    [Fact]
    public async Task FFh_is_no_element_a_VAR_could_keep()
    {
        DeviceDocument document = await Open();
        Add(document, CanOpenObjectType.Record, Sub(0xFF, CanOpenDataType.Integer8, "7"));

        ObjectRetyping.ElementKeptByVar(Object(document, 0x2100)).Should().BeNull();
        ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var).Apply();

        Object(document, 0x2100).DataType.Should().Be(CanOpenDataType.Unsigned32);
        Object(document, 0x2100).DefaultValue.Should().BeNull();
    }

    [Fact]
    public async Task A_VAR_becomes_a_DOMAIN_without_limits_and_mapping_and_back()
    {
        DeviceDocument document = await Open("lf.dcf");
        CanOpenObject original = Add(document, CanOpenObjectType.Var);
        original.AccessType = AccessType.WriteOnly;
        original.LowLimit = "1";
        original.HighLimit = "9";
        original.PdoMapping = true;
        original.SrdoMapping = true;
        original.InvertedSrad = "0x210100";
        original.Denotation = "Firmware";

        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Domain));

        CanOpenObject domain = Object(document, 0x2100);
        domain.ObjectType.Should().Be(CanOpenObjectType.Domain);
        domain.DataType.Should().Be(CanOpenDataType.Domain);
        domain.AccessType.Should().Be(AccessType.WriteOnly);
        domain.LowLimit.Should().BeNull();
        domain.HighLimit.Should().BeNull();
        domain.PdoMapping.Should().BeFalse();
        domain.SrdoMapping.Should().BeFalse();
        domain.InvertedSrad.Should().BeNull();
        domain.Denotation.Should().Be("Firmware");
        ObjectRetyping.DataTypeChoices(domain, null).Should().BeEmpty();

        domain.UploadFile = "up.bin";
        domain.DownloadFile = "down.bin";
        RevertRestores(document, ObjectRetyping.ChangeObjectType(document, 0x2100, CanOpenObjectType.Var));

        CanOpenObject variable = Object(document, 0x2100);
        variable.DataType.Should().Be(CanOpenDataType.Unsigned32);
        variable.AccessType.Should().Be(AccessType.WriteOnly);
        variable.UploadFile.Should().BeNull();
        variable.DownloadFile.Should().BeNull();
    }

    [Fact]
    public async Task The_data_type_of_a_DEFTYPE_can_be_changed_but_not_its_object_type()
    {
        DeviceDocument document = await Open();
        ObjectStructure.AddObject(document, ObjectStructure.CreateObject(0x60, "Type", CanOpenObjectType.DefType, CanOpenDataType.Unsigned32)).Apply();

        ObjectRetyping.ObjectTypeChoices(document, Object(document, 0x60)).Should().BeEmpty();
        ObjectRetyping.ChangeDataType(document, 0x60, null, CanOpenDataType.Unsigned8).Apply();

        Object(document, 0x60).DataType.Should().Be(CanOpenDataType.Unsigned8);
    }

    [Fact]
    public async Task Objects_that_cannot_be_retyped_offer_nothing_and_refuse()
    {
        DeviceDocument document = await Open();
        CanOpenObject target = Object(document, 0x2000);

        target.ObjectType = CanOpenObjectType.DefType;
        Refused();

        target.ObjectType = CanOpenObjectType.Var;
        target.CompactSubObj = 2;
        Refused();
        ObjectRetyping.DataTypeChoices(target, null).Should().BeEmpty();

        target.CompactSubObj = null;
        target.DataType = null;
        Refused(CanOpenObjectType.Domain);

        target.DataType = CanOpenDataType.Integer16;
        document.DataSheet!.AdditionalSections["2000sub1"] = [];
        Refused(CanOpenObjectType.Domain);

        void Refused(byte? left = null)
        {
            ObjectRetyping.ObjectTypeChoices(document, target).Where(t => t != CanOpenObjectType.Var)
                .Should().Equal(left is { } only ? [only] : []);
            Action change = () => ObjectRetyping.ChangeObjectType(document, 0x2000, CanOpenObjectType.Array);
            change.Should().Throw<InvalidOperationException>();
        }
    }

    [Fact]
    public async Task A_change_that_is_not_offered_is_refused()
    {
        DeviceDocument document = await Open();

        Action toDomain = () => ObjectRetyping.ChangeObjectType(document, 0x1018, CanOpenObjectType.Domain);
        Action same = () => ObjectRetyping.ChangeObjectType(document, 0x2000, CanOpenObjectType.Var);
        Action subZero = () => ObjectRetyping.ChangeDataType(document, 0x1018, 0, CanOpenDataType.Unsigned32);
        Action missing = () => ObjectRetyping.ChangeDataType(document, 0x3000, null, CanOpenDataType.Unsigned32);

        toDomain.Should().Throw<InvalidOperationException>();
        same.Should().Throw<InvalidOperationException>();
        subZero.Should().Throw<InvalidOperationException>();
        missing.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task A_data_type_is_offered_for_a_VAR_the_elements_of_an_ARRAY_and_a_sub_object_of_a_RECORD()
    {
        DeviceDocument document = await Open();

        ObjectRetyping.DataTypeChoices(Object(document, 0x2000), null).Should().Equal(ObjectStructure.NewDataTypes);
        ObjectRetyping.DataTypeChoices(Object(document, 0x1018), null).Should().BeEmpty("a RECORD has no data type of its own");
        ObjectRetyping.DataTypeChoices(Object(document, 0x1018), 0).Should().BeEmpty();
        ObjectRetyping.DataTypeChoices(Object(document, 0x1018), 1).Should().Equal(ObjectStructure.NewDataTypes);

        CanOpenObject array = Add(document, CanOpenObjectType.Array, Sub(1, CanOpenDataType.TimeOfDay), Sub(2, CanOpenDataType.TimeOfDay));
        ObjectRetyping.DataTypeChoices(array, null).Should().Equal([CanOpenDataType.TimeOfDay, .. ObjectStructure.NewDataTypes]);
        ObjectRetyping.DataTypeChoices(array, 1).Should().BeEmpty("the elements change together");
        ObjectRetyping.DataTypeChoices(array, 0).Should().BeEmpty();
        ObjectRetyping.CurrentDataType(array, null).Should().Be(CanOpenDataType.TimeOfDay);

        array.SubObjects[2].DataType = CanOpenDataType.Boolean;
        ObjectRetyping.CurrentDataType(array, null).Should().BeNull();

        ObjectRetyping.DataTypeChoices(ObjectStructure.CreateObject(0x2101, "Empty", CanOpenObjectType.Array, 0), null).Should().BeEmpty();
    }

    [Theory]
    [InlineData("200", CanOpenDataType.Unsigned8, "200")]
    [InlineData("0x1F", CanOpenDataType.Unsigned8, "0x1F")]
    [InlineData("256", CanOpenDataType.Unsigned8, null)]
    [InlineData("-1", CanOpenDataType.Unsigned16, null)]
    [InlineData("$NODEID+0x180", CanOpenDataType.Unsigned32, "$NODEID+0x180")]
    [InlineData("$NODEID+0x180", CanOpenDataType.Real32, null)]
    [InlineData("1.5", CanOpenDataType.Unsigned32, null)]
    [InlineData("1.5", CanOpenDataType.VisibleString, "1.5")]
    [InlineData("abc", CanOpenDataType.Integer32, null)]
    public async Task Values_stay_as_written_where_the_new_data_type_takes_them(string value, ushort type, string? expected)
    {
        DeviceDocument document = await Open("lf.dcf");
        CanOpenObject target = Object(document, 0x1017);
        target.DataType = CanOpenDataType.Integer64;
        target.DefaultValue = target.LowLimit = target.HighLimit = target.ParameterValue = value;
        target.PdoMapping = true;
        RevertRestores(document, ObjectRetyping.ChangeDataType(document, 0x1017, null, type));

        CanOpenObject changed = Object(document, 0x1017);

        changed.DataType.Should().Be(type);
        new[] { changed.DefaultValue, changed.LowLimit, changed.HighLimit, changed.ParameterValue }.Should().AllBe(expected);
        changed.PdoMapping.Should().BeTrue();
        changed.AccessType.Should().Be(AccessType.ReadWrite);
    }

    [Fact]
    public async Task All_elements_of_an_ARRAY_change_together_and_sub_index_0_stays()
    {
        DeviceDocument document = await Open();
        CanOpenObject array = Add(
            document, CanOpenObjectType.Array, Sub(1, CanOpenDataType.Unsigned16, "1000"), Sub(5, CanOpenDataType.Unsigned16, "7"));
        RevertRestores(document, ObjectRetyping.ChangeDataType(document, 0x2100, null, CanOpenDataType.Unsigned8));

        CanOpenObject changed = Object(document, 0x2100);

        changed.DataType.Should().BeNull();
        changed.SubObjects[0].Should().BeSameAs(array.SubObjects[0]);
        changed.SubObjects[1].DataType.Should().Be(CanOpenDataType.Unsigned8);
        changed.SubObjects[1].DefaultValue.Should().BeNull();
        changed.SubObjects[5].DataType.Should().Be(CanOpenDataType.Unsigned8);
        changed.SubObjects[5].DefaultValue.Should().Be("7");
    }

    [Fact]
    public async Task Only_the_chosen_sub_object_of_a_RECORD_changes()
    {
        DeviceDocument document = await Open();
        CanOpenObject record = Object(document, 0x1018);
        RevertRestores(document, ObjectRetyping.ChangeDataType(document, 0x1018, 1, CanOpenDataType.Unsigned8));

        CanOpenObject changed = Object(document, 0x1018);

        changed.SubObjects[1].DataType.Should().Be(CanOpenDataType.Unsigned8);
        changed.SubObjects[1].DefaultValue.Should().Be("0x00000001");
        changed.SubObjects[2].Should().BeSameAs(record.SubObjects[2]);
        changed.SubNumber.Should().Be(record.SubNumber);
    }

    // The library cannot write the change into an XML file, so the document could not be saved any more.
    [Fact]
    public async Task An_XML_object_that_refers_to_a_parameter_keeps_its_object_type()
    {
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);
        CanOpenObject target = Object(document, 0x2000);
        target.UniqueIdRef.Should().NotBeNullOrEmpty();
        ObjectRetyping.ObjectTypeChoices(document, target).Should().BeEmpty();

        target.UniqueIdRef = null;
        ObjectRetyping.ObjectTypeChoices(document, target).Should().NotBeEmpty();
    }
}
