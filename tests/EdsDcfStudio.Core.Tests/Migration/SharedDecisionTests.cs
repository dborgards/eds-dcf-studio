using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Migration;

/// <summary>What was decided about one configuration answers the same questions about another.</summary>
public sealed class SharedDecisionTests
{
    private static readonly MigrationDecision Keep = new(MigrationChoice.Keep), Standard = new(MigrationChoice.NewDefault);

    private static DcfMigration Analyze(MigrationDevice old, MigrationDevice next, params (string, string)[] values)
        => DcfMigration.Analyze(old.Dcf(values), old.Eds(), next.Eds(), []);

    [Fact]
    public void Only_a_question_with_the_same_values_is_answered()
    {
        MigrationDevice old = new MigrationDevice().Var(0x2000, U16, "1").Var(0x2001, U16, "1").Var(0x2002, U16, "1").Var(0x2003, U16, "1");
        MigrationDevice next = new MigrationDevice().Var(0x2000, U16, "2").Var(0x2001, U16, "1", high: "5").Var(0x2002, U16, "2").Var(0x2003, U16, "1", high: "5");
        DcfMigration first = Analyze(old, next, ("0x2001", "8"), ("0x2003", "9")), second = Analyze(old, next, ("0x2001", "7"), ("0x2003", "9"));

        second.DecisionsLike(first, new Dictionary<ParameterAddress, MigrationDecision> { [At("0x2000")] = Standard, [At("0x2001")] = Keep, [At("0x2003")] = Keep })
            .Should().BeEquivalentTo(new Dictionary<ParameterAddress, MigrationDecision> { [At("0x2000")] = Standard, [At("0x2003")] = Keep });
    }

    [Fact]
    public void A_mapping_is_answered_as_a_whole_or_not_at_all()
    {
        MigrationDevice Device(params string[] mapping) => new MigrationDevice()
            .Var(0x2000, U16, "1", mappable: true).Var(0x2001, U16, "1", mappable: true).Var(0x2002, U16, "1", mappable: true).Mapping(0x1A00, mapping);
        MigrationDevice next = Device("0x20010010", "0x20020010");
        DcfMigration first = Analyze(Device("0x20000010", "0x20010010"), next);
        Dictionary<ParameterAddress, MigrationDecision> decided = first.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value, _ => Keep);
        decided.Should().HaveCount(2);

        Analyze(Device("0x20000010", "0x20010010"), next).DecisionsLike(first, decided).Should().BeEquivalentTo(decided);
        Analyze(Device("0x20000010", "0x20000010"), next).DecisionsLike(first, decided).Should().BeEmpty("one of the two entries is another");
    }
}
