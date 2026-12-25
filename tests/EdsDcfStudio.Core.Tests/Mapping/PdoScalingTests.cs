using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

/// <summary>Scaling and units of an XDD, applied to the values of a PDO.</summary>
public sealed class PdoScalingTests
{
    private static ApUnit Unit(params (string Language, string Text)[] labels)
    {
        ApUnit unit = new() { Multiplier = "1" };
        unit.LabelGroup.Labels.AddRange(labels.Select(l => new ApLabel { Lang = l.Language, Text = l.Text }));
        return unit;
    }

    // A PDO with one object that refers to a parameter.
    private static PdoLayout Layout(ushort dataType, int bits, string? offset, string? multiplier, ApUnit? unit = null, Action<ApplicationProcess>? change = null)
    {
        DeviceDocument document = PdoLayoutTests.Device((0x2000, dataType, bits));
        ApplicationProcess process = new();
        process.ParameterList.Add(new ApParameter { UniqueId = "P", Offset = offset, Multiplier = multiplier, Unit = unit });
        change?.Invoke(process);
        document.DataSheet!.ApplicationProcess = process;
        document.ObjectDictionary.Objects[0x2000].UniqueIdRef = "P";
        return PdoLayout.ReadAll(document).Should().ContainSingle().Subject;
    }

    private static PdoSignal Signal(ushort dataType, int bits, string? offset, string? multiplier)
        => Layout(dataType, bits, offset, multiplier).Signals[0];

    private static PdoValue Raw(PdoSignal signal, string text)
    {
        signal.TryParse(text, out PdoValue value).Should().Be(PdoValueError.None);
        return value;
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned16, 16, null, "0.1", "250", "25")]
    [InlineData(CanOpenDataType.Unsigned8, 8, null, "0.1", "3", "0.3")]
    [InlineData(CanOpenDataType.Integer16, 16, "-400", "0.1", "610", "21")]
    [InlineData(CanOpenDataType.Integer16, 16, " ", "1E-1", "-5", "-0.5")]
    [InlineData(CanOpenDataType.Unsigned64, 64, "1", "0.001", "18446744073709551615", "18446744073709551.616")]
    [InlineData(CanOpenDataType.Real32, 32, null, "10", "0.1", "1")]
    public void The_offset_is_added_before_the_multiplier_counts(ushort dataType, int bits, string? offset, string multiplier, string raw, string scaled)
    {
        PdoSignal signal = Signal(dataType, bits, offset, multiplier);

        PdoScaling.Write(signal.Scaling!.Apply(Raw(signal, raw))!.Value).Should().Be(scaled);
        signal.Scaling.TryParse(signal, scaled, out PdoValue back).Should().Be(PdoValueError.None);
        back.Text.Should().Be(raw);
        signal.Scaling.RoundedTo(scaled, back).Should().BeNull();
    }

    [Theory]
    [InlineData(CanOpenDataType.Real32, "1", "NaN")]
    [InlineData(CanOpenDataType.Real32, "1", "1E+30")]
    [InlineData(CanOpenDataType.Real32, "1", "1E-35")]
    [InlineData(CanOpenDataType.Real32, "100", "1E+27")]
    [InlineData(CanOpenDataType.Real32, "1E-20", "1E-20")]
    public void A_number_that_decimal_cannot_hold_has_no_engineering_value(ushort dataType, string multiplier, string raw)
    {
        PdoSignal signal = Signal(dataType, 32, null, multiplier);

        signal.Scaling!.Apply(Raw(signal, raw)).Should().BeNull();
    }

    [Theory]
    [InlineData(CanOpenDataType.Real32, 32, "0")]
    [InlineData(CanOpenDataType.Real32, 32, "-0")]
    [InlineData(CanOpenDataType.Real64, 64, "0")]
    [InlineData(CanOpenDataType.Real64, 64, "-0")]
    [InlineData(CanOpenDataType.Unsigned8, 8, "0")]
    public void Zero_is_zero(ushort dataType, int bits, string raw)
    {
        PdoSignal signal = Signal(dataType, bits, null, "0.1");

        signal.Scaling!.Apply(Raw(signal, raw)).Should().Be(0);
    }

    [Fact]
    public void What_is_typed_is_rounded_to_what_the_object_can_have_or_refused()
    {
        PdoSignal signal = Signal(CanOpenDataType.Unsigned16, 16, null, "0.1");
        PdoScaling scaling = signal.Scaling!;

        scaling.TryParse(signal, "25,06", out PdoValue value).Should().Be(PdoValueError.None);
        value.Text.Should().Be("251");
        scaling.RoundedTo("25,06", value).Should().Be(25.1m);

        scaling.TryParse(signal, "-1", out _).Should().Be(PdoValueError.OutOfRange);
        scaling.TryParse(signal, "1E28", out _).Should().Be(PdoValueError.OutOfRange);
        scaling.TryParse(signal, "bar", out _).Should().Be(PdoValueError.NotANumber);
        scaling.TryParse(signal, null, out _).Should().Be(PdoValueError.NotANumber);

        PdoSignal real = Signal(CanOpenDataType.Real32, 32, null, "3");
        real.Scaling!.TryParse(real, "1", out PdoValue third).Should().Be(PdoValueError.None);
        real.Scaling.RoundedTo("1", third).Should().BeNull("a REAL is always rounded");
    }

    [Theory]
    [InlineData("x", null)]
    [InlineData(null, "x")]
    [InlineData(null, "0")]
    public void A_scaling_that_is_none_is_not_applied(string? offset, string? multiplier)
    {
        PdoSignal signal = Signal(CanOpenDataType.Unsigned8, 8, offset, multiplier);

        signal.Scaling!.IsReadable.Should().BeFalse();
        signal.Scaling.Changes.Should().BeFalse();
        signal.Scaling.Apply(Raw(signal, "1")).Should().BeNull();
        signal.Scaling.RoundedTo("1", Raw(signal, "1")).Should().BeNull();
        (signal.Scaling.OffsetText, signal.Scaling.MultiplierText).Should().Be((offset, multiplier));
    }

    [Fact]
    public void What_a_parameter_leaves_open_comes_from_its_templates()
    {
        ApUnit bar = Unit(("en", "bar"));
        PdoScaling scaling = Layout(CanOpenDataType.Unsigned8, 8, null, "0.5", change: process =>
        {
            process.ParameterList[0].TemplateIdRef = "T1";
            process.TemplateList = new ApTemplateList();
            process.TemplateList.ParameterTemplates.Add(new ApParameterTemplate { UniqueId = "T1", Multiplier = "7", Offset = "3", TemplateIdRef = "T2" });
            process.TemplateList.ParameterTemplates.Add(new ApParameterTemplate { UniqueId = "T2", Offset = "9", Unit = bar, TemplateIdRef = "T1" });
        }).Signals[0].Scaling!;

        (scaling.Offset, scaling.Multiplier).Should().Be((3m, 0.5m));
        scaling.Unit.Should().BeSameAs(bar);

        PdoScaling Under(ApParameterTemplate template, ApUnit? unit) => Layout(CanOpenDataType.Unsigned8, 8, null, null, unit, process =>
        {
            process.ParameterList[0].TemplateIdRef = "T";
            process.TemplateList = new ApTemplateList();
            process.TemplateList.ParameterTemplates.Add(template);
        }).Signals[0].Scaling!;
        PdoScaling doubled = Under(new ApParameterTemplate { UniqueId = "T", Multiplier = "2", Unit = Unit() }, bar);
        (doubled.Changes, doubled.Multiplier).Should().Be((true, 2m));
        doubled.Unit.Should().BeSameAs(bar, "the parameter has its own");
        Under(new ApParameterTemplate { UniqueId = "T", Offset = "2" }, null).Changes.Should().BeTrue();
        Under(new ApParameterTemplate { UniqueId = "another" }, null).Changes.Should().BeFalse();
        Layout(CanOpenDataType.Unsigned8, 8, null, null, change: p => p.ParameterList[0].TemplateIdRef = "gone").Signals[0].Scaling!.Changes.Should().BeFalse();
    }

    [Fact]
    public void Without_a_parameter_or_a_number_there_is_no_scaling()
    {
        Layout(CanOpenDataType.Unsigned8, 8, null, "2", change: p => p.ParameterList.Clear()).Signals[0].Scaling.Should().BeNull();
        DeviceDocument eds = PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned8, 8));
        PdoScaling.Of(eds, "P").Should().BeNull();
        PdoScaling.Of(eds, string.Empty).Should().BeNull();
        Signal(CanOpenDataType.VisibleString, 8, null, "2").Scaling.Should().BeNull();
        PdoLayout.ReadAll(PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned8, 8), (0x0005, 0, 8)))[0].Signals.Should().OnlyContain(s => s.Scaling == null);
    }

    [Fact]
    public void A_sub_object_has_the_scaling_of_its_own_parameter_also_in_a_configuration()
    {
        DeviceConfigurationFile configuration = new() { ApplicationProcess = new ApplicationProcess() };
        configuration.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P", Multiplier = "2" });
        PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned8, 8), (0x2001, CanOpenDataType.Unsigned8, 8)).ObjectDictionary.Objects.ToList()
            .ForEach(o => configuration.ObjectDictionary.Objects[o.Key] = o.Value);
        configuration.ObjectDictionary.Objects[0x2000].SubObjects[0] = new CanOpenSubObject { DataType = CanOpenDataType.Unsigned8, UniqueIdRef = "P" };
        configuration.ObjectDictionary.Objects[0x2001].SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DataType = CanOpenDataType.Unsigned8, UniqueIdRef = "P" };

        IReadOnlyList<PdoSignal> signals = PdoLayout.ReadAll(DeviceDocument.ForNewConfiguration("node.xdc", configuration, DeviceDescriptionFormat.Xdc))[0].Signals;

        signals[0].Scaling!.Multiplier.Should().Be(2);
        (signals[1].DataType, signals[1].Scaling).Should().Be((null, null), "sub-index 0 is not there");
    }

    [Fact]
    public void The_unit_is_named_in_the_language_asked_for()
    {
        static string Name(ApUnit? unit, string language) => Layout(CanOpenDataType.Unsigned8, 8, null, null, unit).Signals[0].Scaling!.UnitIn(language);

        ApUnit percent = Unit(("fr", "pour cent"), ("en-US", "percent"), ("de-DE", " Prozent "));
        Name(percent, "de").Should().Be("Prozent");
        Name(percent, "ja").Should().Be("percent");
        Name(Unit(("fr", "pour cent")), "de").Should().Be("pour cent");
        Name(new ApUnit { UnitUri = "urn:bar" }, "de").Should().Be("urn:bar");
        Name(new ApUnit(), "de").Should().BeEmpty();
        Name(null, "de").Should().BeEmpty();
    }

    [Fact]
    public void Units_are_compared_in_a_language_both_have()
    {
        static bool Differ(ApUnit? left, ApUnit? right)
        {
            PdoScaling Scaling(ApUnit? unit) => Layout(CanOpenDataType.Unsigned8, 8, null, null, unit).Signals[0].Scaling!;
            return Scaling(left).HasOtherUnitThan(Scaling(right));
        }

        Differ(Unit(("en", "bar")), Unit(("en", "mbar"))).Should().BeTrue();
        Differ(Unit(("en", "percent"), ("de", "Prozent")), Unit(("de", "Prozent"))).Should().BeFalse();
        Differ(Unit(("en", "percent")), Unit(("de", "Prozent"))).Should().BeFalse("no language says so");
        Differ(Unit(("en", "bar")), null).Should().BeFalse();
        Differ(null, Unit(("en", "bar"))).Should().BeFalse();
        Differ(new ApUnit { UnitUri = "urn:bar" }, new ApUnit { UnitUri = "urn:mbar" }).Should().BeTrue();
        Differ(new ApUnit { UnitUri = "urn:bar" }, new ApUnit { UnitUri = "urn:bar" }).Should().BeFalse();
        Differ(new ApUnit { UnitUri = "urn:bar" }, new ApUnit()).Should().BeFalse();
        Differ(new ApUnit(), new ApUnit { UnitUri = "urn:bar" }).Should().BeFalse();
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned16, 16, null, "0.1", null, "0.01")]
    [InlineData(CanOpenDataType.Real32, 32, null, "0.1", null, "0.01")]
    [InlineData(CanOpenDataType.Real32, 32, "0", null, "1", null)]
    // Equal for a one, so that only the zero shows it.
    [InlineData(CanOpenDataType.Boolean, 1, "0", "2", "1", "1")]
    public void Another_scaling_is_a_counterexample_although_every_bit_is_the_same(ushort dataType, int bits, string? offset, string? multiplier, string? otherOffset, string? otherMultiplier)
    {
        PdoLayoutComparison comparison = new(Layout(dataType, bits, offset, multiplier), Layout(dataType, bits, otherOffset, otherMultiplier));

        IReadOnlyList<byte> frame = comparison.FindCounterexample()!;

        comparison.Pairs[0].Differs(frame).Should().BeTrue();
    }

    [Fact]
    public void Another_unit_is_a_difference_and_what_one_file_does_not_say_is_none()
    {
        PdoLayout bar = Layout(CanOpenDataType.Unsigned8, 8, null, "0.1", Unit(("en", "bar")));

        new PdoLayoutComparison(bar, Layout(CanOpenDataType.Unsigned8, 8, null, "0.1", Unit(("en", "mbar")))).FindCounterexample().Should().NotBeNull();
        new PdoLayoutComparison(bar, Layout(CanOpenDataType.Unsigned8, 8, "0", "0.10", Unit(("en", "bar")))).FindCounterexample().Should().BeNull();
        new PdoLayoutComparison(bar, Layout(CanOpenDataType.Unsigned8, 8, null, "x")).FindCounterexample().Should().BeNull();
        new PdoLayoutComparison(Layout(CanOpenDataType.Unsigned8, 8, null, "x"), bar).FindCounterexample().Should().BeNull();
        PdoLayout eds = PdoLayout.ReadAll(PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned8, 8)))[0];
        new PdoLayoutComparison(bar, eds).FindCounterexample().Should().BeNull();
        new PdoLayoutComparison(eds, bar).FindCounterexample().Should().BeNull();
    }

    [Fact]
    public void A_REAL_that_cannot_be_scaled_is_compared_raw()
    {
        PdoSignal left = Signal(CanOpenDataType.Real32, 32, null, "10");
        PdoSignal right = Signal(CanOpenDataType.Real32, 32, null, "1");
        PdoSignalPair pair = new(left, right);

        // Too large for ten times as much, and for both.
        pair.Differs(left.Write(new byte[4], Raw(left, "1E+28"))).Should().BeFalse();
        pair.Differs(left.Write(new byte[4], Raw(left, "1E+30"))).Should().BeFalse();
    }

    // Every pair of a few scalings for an object of four bits, against all its frames.
    [Fact]
    public void A_counterexample_is_found_exactly_when_there_is_one()
    {
        PdoLayout[] layouts =
        [
            .. from type in new[] { CanOpenDataType.Unsigned8, CanOpenDataType.Integer8 }
               from offset in new[] { -1, 0, 1, 7 }
               from multiplier in new[] { "-1", "0.5", "1", "2" }
               select Layout(type, 4, offset.ToString(CultureInfo.InvariantCulture), multiplier),
        ];
        foreach ((PdoLayout left, PdoLayout right) in layouts.SelectMany(l => layouts, (l, r) => (l, r)))
        {
            PdoLayoutComparison comparison = new(left, right);
            bool exists = Enumerable.Range(0, 16).Any(i => comparison.Pairs[0].Differs([(byte)i]));

            IReadOnlyList<byte>? found = comparison.FindCounterexample();

            (found is not null).Should().Be(exists);
            (found is null || comparison.Pairs[0].Differs(found)).Should().BeTrue();
        }
    }
}
