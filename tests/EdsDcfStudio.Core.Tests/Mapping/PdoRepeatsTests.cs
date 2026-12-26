using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class PdoRepeatsTests
{
    private static Pdo Pdo(PdoDirection direction, int number, int count, bool switchedOff, params string[] entries) => new()
    {
        Direction = direction,
        Number = number,
        CommunicationIndex = (ushort)((direction == PdoDirection.Receive ? 0x1400 : 0x1800) + number - 1),
        MappingIndex = (ushort)((direction == PdoDirection.Receive ? 0x1600 : 0x1A00) + number - 1),
        HasCommunication = true,
        HasMapping = true,
        CobId = new PdoCobId("0x180", 0x180, false, switchedOff),
        State = PdoMappingState.Mapped,
        MappedCount = count,
        Entries = [.. entries.Select((raw, i) => new PdoEntry((byte)(i + 1), raw, PdoMappingEntry.Parse(raw, null), i < count ? i * 8 : null))],
    };

    private static Pdo Pdo(PdoDirection direction, int number, params string[] entries) => Pdo(direction, number, entries.Length, false, entries);

    [Fact]
    public void An_object_in_two_PDOs_names_the_other_one()
    {
        var repeats = PdoRepeats.Find([
            Pdo(PdoDirection.Receive, 1, "0x60400010"),
            Pdo(PdoDirection.Receive, 2, "0x60400010", "0x60600008"),
            Pdo(PdoDirection.Receive, 3, "0x607A0020", "0x60400010"),
        ]);

        repeats.Keys.Should().BeEquivalentTo(new (ushort, byte)[] { (0x1600, 1), (0x1601, 1), (0x1602, 2) });
        repeats[(0x1600, 1)].InSamePdo.Should().BeFalse();
        repeats[(0x1601, 1)].OtherPdos.Select(p => p.Number).Should().Equal(1, 3);
    }

    [Fact]
    public void An_object_twice_in_one_PDO_is_told_apart_from_one_in_another()
    {
        var repeats = PdoRepeats.Find([Pdo(PdoDirection.Transmit, 1, "0x60410010", "0x60410010"), Pdo(PdoDirection.Transmit, 2, "0x60410010")]);

        repeats[(0x1A00, 1)].InSamePdo.Should().BeTrue();
        repeats[(0x1A00, 2)].OtherPdos.Select(p => p.Number).Should().Equal(2);
        repeats[(0x1A01, 1)].InSamePdo.Should().BeFalse();
        repeats[(0x1A01, 1)].OtherPdos.Select(p => p.Number).Should().Equal([1], "it is one PDO, however often it maps the object");
    }

    [Fact]
    public void Another_sub_index_the_other_direction_and_gaps_are_no_repeats()
        => PdoRepeats.Find([
            Pdo(PdoDirection.Receive, 1, "0x62000108", "0x62000208", "0x00050008", "0x00050008"),
            Pdo(PdoDirection.Transmit, 1, "0x62000108"),
        ]).Should().BeEmpty();

    [Fact]
    public void Entries_that_are_not_counted_and_PDOs_that_are_switched_off_take_no_part()
        => PdoRepeats.Find([
            Pdo(PdoDirection.Receive, 1, "0x60400010"),
            Pdo(PdoDirection.Receive, 2, 1, false, "0x60600008", "0x60400010"),
            Pdo(PdoDirection.Receive, 3, 1, true, "0x60400010"),
        ]).Should().BeEmpty();
}
