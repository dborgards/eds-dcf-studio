using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ValuesInContextTests
{
    private static async Task<Harness> OpenAsync(string file)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    private static ObjectEntryViewModel Row(Harness harness, string address)
        => harness.Document.Rows.Single(r => (r.IsSubObject ? $"{r.IndexText}:{r.SubIndexText}" : r.IndexText) == address);

    [Fact]
    public async Task Values_show_the_other_notation_and_the_data_type_adds_bit_length_and_range()
    {
        Harness harness = await OpenAsync("sample-node.dcf");

        ObjectEntryViewModel vendor = Row(harness, "0x1018:0x01");
        vendor.DefaultValue.Should().Be("0x00000001");
        vendor.DefaultValueOther.Should().Be("1");
        vendor.BitLengthText.Should().Be("32 bit");
        vendor.ValueRangeText.Should().Be("0 … 4294967295");

        ObjectEntryViewModel heartbeat = Row(harness, "0x1017");
        heartbeat.Value.Should().Be("500");
        heartbeat.ValueOther.Should().Be("0x1F4");
        heartbeat.DefaultValueOther.Should().Be("0x0");

        ObjectEntryViewModel setpoint = Row(harness, "0x2000");
        setpoint.LowLimitOther.Should().Be("0xFC18");
        setpoint.HighLimitOther.Should().Be("0x3E8");
        setpoint.BitLengthText.Should().Be("16 bit");
        setpoint.ValueRangeText.Should().Be("-32768 … 32767");
    }

    [Fact]
    public async Task An_object_without_a_fixed_width_type_has_no_bit_length_or_range()
    {
        Harness harness = await OpenAsync("sample-node.dcf");

        ObjectEntryViewModel identity = Row(harness, "0x1018");
        identity.HasBitLength.Should().BeFalse();
        identity.HasValueRange.Should().BeFalse();
        identity.BitLengthText.Should().BeEmpty();
        identity.ValueRangeText.Should().BeEmpty();
    }

    [Fact]
    public async Task A_dcf_resolves_node_id_expressions_with_its_node_id()
    {
        Harness harness = await OpenAsync("sample-nodeid.dcf");

        ObjectEntryViewModel entry = Row(harness, "0x2001");
        entry.DefaultValue.Should().Be("$NODEID+0x200");
        entry.DefaultValueOther.Should().Be("0x205 · 517");
        entry.ValueOther.Should().Be("0x205 · 517");
    }

    [Fact]
    public async Task An_eds_shows_a_node_id_expression_unresolved()
    {
        Harness harness = await OpenAsync("sample-nodeid.eds");

        ObjectEntryViewModel entry = Row(harness, "0x2001");
        entry.DefaultValue.Should().Be("$NODEID+0x200");
        entry.DefaultValueOther.Should().BeNull();
    }

    [Fact]
    public async Task The_bit_length_is_rendered_again_when_the_language_changes()
    {
        Harness harness = await OpenAsync("sample-node.dcf");
        ObjectEntryViewModel entry = Row(harness, "0x1018:0x01");

        harness.Localizer.SetLanguage("de");

        entry.BitLengthText.Should().Be("32 Bit");
    }
}
