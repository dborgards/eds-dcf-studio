using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class NodeIdAnalysisTests
{
    private static ObjectDictionary Dictionary(params CanOpenObject[] objects)
    {
        var dictionary = new ObjectDictionary();
        foreach (CanOpenObject o in objects)
        {
            dictionary.Objects[o.Index] = o;
        }

        return dictionary;
    }

    private static CanOpenObject Var(string? value, ushort dataType = CanOpenDataType.Unsigned32, string? low = null, string? high = null, ushort index = 0x2000)
        => new() { Index = index, ParameterName = "Value", DataType = dataType, DefaultValue = value, LowLimit = low, HighLimit = high };

    private static CanOpenObject Record(ushort index, params (byte Sub, string Value)[] values)
    {
        var record = new CanOpenObject { Index = index, ParameterName = "Record", ObjectType = 9 };
        foreach ((byte sub, string value) in values)
        {
            record.SubObjects[sub] = new CanOpenSubObject { SubIndex = sub, ParameterName = "Entry", DataType = CanOpenDataType.Unsigned32, DefaultValue = value };
        }

        return record;
    }

    private static string Text(NodeIdProblem p)
        => $"{p.Kind} {p.NodeIds[0]}-{p.NodeIds[^1]}/{p.NodeIds.Count}" + (p.Other is { } o ? $" {o.Index:X4}:{o.SubIndex}" : string.Empty);

    private static string[] Problems(params CanOpenObject[] objects)
        => [.. NodeIdAnalysis.Analyze(Dictionary(objects)).SelectMany(r => r.Problems).Select(Text)];

    [Fact]
    public void A_formula_is_evaluated_for_the_first_and_the_last_node()
    {
        NodeIdResult result = NodeIdAnalysis.Analyze(Dictionary(Var("$NODEID+0x180"), Var("5", index: 0x2001))).Should().ContainSingle().Subject;

        (result.Formula.Index, result.Formula.SubIndex, result.Formula.Keyword).Should().Be(((ushort)0x2000, null, "DefaultValue"));
        (result.Formula.Describe(1), result.Formula.Describe(127)).Should().Be(("0x181", "0x1FF"));
        result.Problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData("$NODEID+0xF0", CanOpenDataType.Unsigned8, "OutOfRange 16-127/112")]
    [InlineData("$NODEID-10", CanOpenDataType.Unsigned8, "OutOfRange 1-9/9")]
    [InlineData("$NODEID-0x8000000000000002", CanOpenDataType.Integer64, "OutOfRange 1-1/1")]
    [InlineData("$NODEID-0x800000000000007F", CanOpenDataType.Integer64, "OutOfRange 1-126/126")]
    [InlineData("$NODEID+0xFFFFFFFFFFFFFFFE", CanOpenDataType.Unsigned64, "OutOfRange 2-127/126")]
    [InlineData("$NODEID+10", CanOpenDataType.Integer8, "OutOfRange 118-127/10")]
    [InlineData("0x10+2*$NODEID", CanOpenDataType.Unsigned8, "OutOfRange 120-127/8")]
    [InlineData("$NODEID+0xFFFFFFF0", CanOpenDataType.Unsigned32, "OutOfRange 16-127/112")]
    [InlineData("$NODEID+0xFFFFFFFFFFFFFFF0", CanOpenDataType.Unsigned64, "OutOfRange 16-127/112")]
    [InlineData("$NODEID/2", CanOpenDataType.Unsigned32, "NotEvaluable 1-127/127")]
    [InlineData("0x180+$NODEID", CanOpenDataType.Unsigned32, "NotEvaluable 1-127/127")]
    [InlineData("$NODEID", CanOpenDataType.Real32, "NotEvaluable 1-127/127")]
    [InlineData("$NODEID", CanOpenDataType.Boolean, "NotEvaluable 1-127/127")]
    public void A_result_that_does_not_exist_names_the_node_ids(string formula, ushort dataType, string problem)
        => Problems(Var(formula, dataType)).Should().Equal(problem);

    [Fact]
    public void A_text_with_the_marker_is_no_formula()
        => NodeIdAnalysis.Analyze(Dictionary(Var("Node $NODEID", CanOpenDataType.VisibleString))).Should().BeEmpty();

    [Theory]
    [InlineData("$NODEID+100", "0", "200", "OutsideLimits 101-127/27")]
    [InlineData("50", "$NODEID", "200", "OutsideLimits 51-127/77")]
    [InlineData("$NODEID", "$NODEID", "$NODEID+1", null)]
    [InlineData("$NODEID", "0", "$NODEID-1", "OutsideLimits 1-127/127")]
    [InlineData(null, "$NODEID", "100", "LimitsReversed 101-127/27")]
    [InlineData(null, "$NODEID+10", "$NODEID", "LimitsReversed 1-127/127")]
    public void Limits_are_compared_for_every_node_and_told_once(string? value, string low, string high, string? problem)
        => Problems(Var(value, CanOpenDataType.Unsigned16, low, high)).Should().Equal(problem is null ? [] : [problem]);

    [Theory]
    [InlineData((ushort)0x1800, "$NODEID+0x7F0", "IdentifierTooLong 16-127/112", "ReservedIdentifier 1-15/15")]
    [InlineData((ushort)0x1800, "$NODEID+0x680", "ReservedIdentifier 96-127/32", null)]
    [InlineData((ushort)0x1400, "$NODEID+0x600", "ReservedIdentifier 1-127/127", null)]
    [InlineData((ushort)0x1200, "$NODEID+0x600", null, null)]
    [InlineData((ushort)0x1201, "$NODEID+0x600", "ReservedIdentifier 1-127/127", null)]
    [InlineData((ushort)0x1800, "$NODEID+0x20000800", null, null)]
    [InlineData((ushort)0x1800, "$NODEID+0x80000000", null, null)]
    [InlineData((ushort)0x1800, "$NODEID+0x40000180", null, null)]
    [InlineData((ushort)0x2100, "$NODEID+0x7F0", null, null)]
    public void The_identifier_of_a_cob_id_is_checked(ushort index, string formula, string? first, string? second)
        => Problems(Record(index, (1, formula))).Should().BeEquivalentTo(new[] { first, second }.OfType<string>());

    [Fact]
    public void Two_objects_that_send_the_same_identifier_are_found()
    {
        Problems(Record(0x1800, (1, "$NODEID+0x180")), Record(0x1801, (1, "0x185"))).Should().Equal("SameIdentifier 5-5/1 1801:1");
        Problems(Record(0x1800, (1, "$NODEID+0x180")), Record(0x1801, (1, "$NODEID+0x180")))
            .Should().Equal("SameIdentifier 1-127/127 1801:1", "SameIdentifier 1-127/127 1800:1");
        Problems(Record(0x1400, (1, "$NODEID+0x200")), Record(0x1800, (1, "$NODEID+0x200"))).Should().HaveCount(2, "a device does not receive its own frame");
        Problems(Record(0x1800, (1, "$NODEID+0x180")), Record(0x1801, (1, "$NODEID+0x80000180"))).Should().BeEmpty("the second one is switched off");
        Problems(Record(0x1400, (1, "$NODEID+0x200")), Record(0x1401, (1, "$NODEID+0x200"))).Should().BeEmpty("two objects may receive the same frame");
    }

    // The identifier 0x10A of node-ID 10 is restricted wherever the COB-ID is in use.
    [Theory]
    [InlineData((ushort)0x1005, null, "$NODEID+0x100", true)]
    [InlineData((ushort)0x1006, null, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1012, null, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1012, null, "$NODEID+0x40000100", true)]
    [InlineData((ushort)0x1012, null, "$NODEID+0x80000100", true)]
    [InlineData((ushort)0x1014, null, "$NODEID+0x100", true)]
    [InlineData((ushort)0x1014, null, "$NODEID+0x80000100", false)]
    [InlineData((ushort)0x1014, (byte)0, "$NODEID+0x100", true)]
    [InlineData((ushort)0x1014, (byte)1, "$NODEID+0x100", false)]
    [InlineData((ushort)0x11FF, (byte)1, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1200, (byte)0, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1200, (byte)2, "$NODEID+0x100", true)]
    [InlineData((ushort)0x12FF, (byte)1, "$NODEID+0x100", true)]
    [InlineData((ushort)0x12FF, (byte)3, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1300, (byte)1, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1400, (byte)2, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1400, null, "$NODEID+0x100", false)]
    [InlineData((ushort)0x1800, null, "$NODEID+0x100", false)]
    [InlineData((ushort)0x15FF, (byte)1, "$NODEID+0x100", true)]
    [InlineData((ushort)0x1600, (byte)1, "$NODEID+0x100", false)]
    [InlineData((ushort)0x19FF, (byte)1, "$NODEID+0x100", true)]
    [InlineData((ushort)0x1A00, (byte)1, "$NODEID+0x100", false)]
    public void Only_a_cob_id_that_is_in_use_is_checked(ushort index, byte? sub, string formula, bool isChecked)
        => Problems(sub is { } s ? Record(index, (s, formula)) : Var(formula, index: index)).Should().HaveCount(isChecked ? 1 : 0);

    [Theory]
    [InlineData("$NODEID", "ReservedIdentifier 1-127/127")]
    [InlineData("$NODEID+0x7F", null)]
    [InlineData("$NODEID+0x81", null)]
    [InlineData("$NODEID+0x100", "ReservedIdentifier 1-127/127")]
    [InlineData("$NODEID+0x180", null)]
    [InlineData("$NODEID+0x501", null)]
    [InlineData("$NODEID+0x580", "ReservedIdentifier 1-127/127")]
    [InlineData("$NODEID+0x660", "ReservedIdentifier 1-31/31")]
    [InlineData("$NODEID+0x6DF", "ReservedIdentifier 1-127/126")]
    public void The_restricted_identifiers_are_those_of_cia_301(string formula, string? problem)
        => Problems(Record(0x1800, (1, formula))).Should().Equal(problem is null ? [] : [problem]);

    [Theory]
    [InlineData((ushort)0x1200, "$NODEID+0x600", "$NODEID+0x580", null, null)]
    [InlineData((ushort)0x1280, "$NODEID+0x600", "$NODEID+0x580", null, null)]
    [InlineData((ushort)0x12FF, "$NODEID+0x600", "$NODEID+0x580", null, null)]
    [InlineData((ushort)0x1200, "$NODEID+0x580", "$NODEID+0x600", "ReservedIdentifier 1-127/127", "ReservedIdentifier 1-127/127")]
    [InlineData((ushort)0x1280, "$NODEID+0x580", "$NODEID+0x600", "ReservedIdentifier 1-127/127", "ReservedIdentifier 1-127/127")]
    [InlineData((ushort)0x1201, "$NODEID+0x600", "$NODEID+0x580", "ReservedIdentifier 1-127/127", "ReservedIdentifier 1-127/127")]
    [InlineData((ushort)0x1200, "$NODEID+0x601", "$NODEID+0x57F", "ReservedIdentifier 1-126/126", "ReservedIdentifier 2-127/126")]
    public void The_default_sdo_has_its_identifiers_only_in_their_direction(ushort index, string toServer, string fromServer, string? first, string? second)
        => Problems(Record(index, (1, toServer), (2, fromServer))).Should().Equal(new[] { first, second }.OfType<string>());

    // The TPDO sends 0x18A with node-ID 10.
    [Theory]
    [InlineData((ushort)0x1005, null, "0x18A")]
    [InlineData((ushort)0x1012, null, "0xC000018A")]
    [InlineData((ushort)0x1014, null, "0x18A")]
    [InlineData((ushort)0x1201, (byte)2, "0x18A")]
    [InlineData((ushort)0x1280, (byte)1, "0x18A")]
    public void The_identifier_of_every_service_is_compared(ushort index, byte? sub, string value)
        => Problems(sub is { } s ? Record(index, (s, value)) : Var(value, index: index), Record(0x1800, (1, "$NODEID+0x180")))
            .Should().Equal($"SameIdentifier 10-10/1 {index:X4}:{sub}");

    // The RPDO receives 0x20A with node-ID 10, so only a service that sends conflicts with it.
    [Theory]
    [InlineData((ushort)0x1005, null, "0x20A", false)]
    [InlineData((ushort)0x1005, null, "0x4000020A", true)]
    [InlineData((ushort)0x1012, null, "0x8000020A", false)]
    [InlineData((ushort)0x1012, null, "0x4000020A", true)]
    [InlineData((ushort)0x1014, null, "0x20A", true)]
    [InlineData((ushort)0x1201, (byte)1, "0x20A", false)]
    [InlineData((ushort)0x1201, (byte)2, "0x20A", true)]
    [InlineData((ushort)0x1280, (byte)1, "0x20A", true)]
    [InlineData((ushort)0x1280, (byte)2, "0x20A", false)]
    public void A_received_identifier_conflicts_only_with_a_sender(ushort index, byte? sub, string value, bool conflicts)
        => Problems(sub is { } s ? Record(index, (s, value)) : Var(value, index: index), Record(0x1400, (1, "$NODEID+0x200")))
            .Should().HaveCount(conflicts ? 1 : 0);

    [Theory]
    [InlineData("", CanOpenDataType.Unsigned32)]
    [InlineData("-1", CanOpenDataType.Integer32)]
    [InlineData("0x100000185", CanOpenDataType.Unsigned64)]
    public void A_value_that_is_no_cob_id_takes_no_part(string value, ushort dataType)
    {
        CanOpenObject other = Record(0x1801, (1, value));
        other.SubObjects[1].DataType = dataType;

        Problems(Record(0x1800, (1, "$NODEID+0x180")), other).Should().BeEmpty();
    }

    [Theory]
    [InlineData("$NODEID", null)]
    [InlineData(null, "$NODEID")]
    public void One_limit_alone_cannot_be_reversed(string? low, string? high)
        => Problems(Var(null, CanOpenDataType.Unsigned16, low, high)).Should().BeEmpty();

    [Fact]
    public void A_formula_without_a_data_type_is_evaluated()
    {
        CanOpenObject value = Var("$NODEID+0x180");
        value.DataType = null;

        NodeIdResult result = NodeIdAnalysis.Analyze(Dictionary(value)).Should().ContainSingle().Subject;

        result.Problems.Should().BeEmpty();
        result.Formula.Describe(1).Should().Be("0x181");
    }

    [Fact]
    public void A_signed_result_is_written_in_decimal_and_a_real_has_none()
    {
        new NodeIdFormula(0x2000, null, "DefaultValue", CanOpenDataType.Integer16, "$NODEID-10").Describe(1).Should().Be("-9");
        new NodeIdFormula(0x2000, null, "DefaultValue", CanOpenDataType.Real64, "$NODEID").Describe(1).Should().BeNull();
        Problems(Var("$NODEID", CanOpenDataType.Real64)).Should().Equal("NotEvaluable 1-127/127");
    }

    [Fact]
    public void A_configured_number_belongs_to_one_node_and_is_not_judged()
    {
        CanOpenObject configured = Var("$NODEID+0xF0", CanOpenDataType.Unsigned8);
        configured.ParameterValue = "0xF5";

        NodeIdAnalysis.Analyze(Dictionary(configured)).Should().ContainSingle().Which.Formula.Keyword.Should().Be("DefaultValue");
    }

    [Fact]
    public void A_configured_formula_does_not_hide_the_problems_of_the_default()
    {
        CanOpenObject pdo = Record(0x1800, (1, "$NODEID+0x600"));
        pdo.SubObjects[1].ParameterValue = "$NODEID+0x280";
        CanOpenObject second = Record(0x1801, (1, "$NODEID+0x280"));

        NodeIdAnalysis.Analyze(Dictionary(pdo, second)).Select(r => $"{r.Formula.Index:X4} {r.Formula.Keyword} {string.Join("; ", r.Problems.Select(Text))}").Should().Equal(
            "1800 DefaultValue ReservedIdentifier 1-127/127",
            "1800 ParameterValue SameIdentifier 1-127/127 1801:1",
            "1801 DefaultValue SameIdentifier 1-127/127 1800:1");
    }

    [Fact]
    public void Unresolved_names_the_formulas_without_a_result_for_one_node()
    {
        ObjectDictionary dictionary = Dictionary(Var("$NODEID+0xF0", CanOpenDataType.Unsigned8), Var("$NODEID", index: 0x2001));

        NodeIdAnalysis.Unresolved(dictionary, 5).Should().BeEmpty();
        NodeIdAnalysis.Unresolved(dictionary, 20).Select(f => f.Index).Should().Equal((ushort)0x2000);
    }

    public static TheoryData<string> Templates => [.. DeviceTemplates.All.Select(t => t.Id)];

    [Theory]
    [MemberData(nameof(Templates))]
    public void The_templates_work_for_every_node(string id)
    {
        IReadOnlyList<NodeIdResult> results = NodeIdAnalysis.Analyze(DeviceTemplates.All.Single(t => t.Id == id).ReadDocument().ObjectDictionary);

        results.Where(r => r.Problems.Count > 0).Select(r => $"{r.Formula.Index:X4} {r.Formula.Expression} {Text(r.Problems[0])}").Should().BeEmpty();
    }
}
