namespace EdsDcfStudio.Core.Migration;

/// <summary>What becomes of one parameter in the new version.</summary>
public enum MigrationOutcome
{
    /// <summary>The value is taken over as it is.</summary>
    Unchanged,

    /// <summary>The value or its place follows from a rule, or a mapping entry follows an object a rule moved.</summary>
    ByRule,

    /// <summary>The signature of an SRDO (0x13FF) that was right for the old parameters, or is new and right in the new version, is to be
    /// calculated for the new ones. Whether it can be shows with the decisions (<see cref="DcfMigration.Signatures"/>).</summary>
    Recalculated,

    /// <summary>The value is the default of the old version, and the new one has another.</summary>
    DefaultChanged,

    /// <summary>The value lies outside the limits of the new version.</summary>
    OutOfRange,

    /// <summary>The data type changed, or the value does not fit it.</summary>
    DataTypeChanged,

    /// <summary>The PDO or SRDO mapping entry names an object that is gone, cannot be mapped or has another length,
    /// or the new version has no place for all entries of the mapping.</summary>
    MappingBroken,

    /// <summary>The rule cannot convert the value: it is no number, or the result is no whole one where that is needed.</summary>
    RuleFailed,

    /// <summary>The new version does not have the parameter.</summary>
    Removed,

    /// <summary>The new version does not let the parameter be written; the configured value is lost.</summary>
    ReadOnly,

    /// <summary>
    /// The configured value would say, or said, that the configuration is confirmed (0x13FE). It is about the old
    /// parameters, and only the device confirms the new ones, so it is lost.
    /// </summary>
    ConfirmationDropped,

    /// <summary>The old version does not have the parameter; it starts with its default.</summary>
    New,
}

/// <summary>One parameter in the step from the old version to the new one.</summary>
/// <param name="Outcome">What becomes of it.</param>
/// <param name="Source">Where it is in the old version; <see langword="null"/> for a new one.</param>
/// <param name="Target">Where it is in the new version; <see langword="null"/> for one that is gone.</param>
/// <param name="Name">Its name; that of the new version where there is one.</param>
/// <param name="OldValue">The value the node has now: the configured one, or else the default.</param>
/// <param name="IsConfigured">Whether <paramref name="OldValue"/> stands in the DCF as configured value.</param>
/// <param name="OldDefault">The default of the old version for this node.</param>
/// <param name="NewDefault">The default of the new version for this node.</param>
/// <param name="Kept">The old value as the new version writes it: converted by a rule, or into another data type.</param>
/// <param name="CanKeep">Whether <paramref name="Kept"/> can be written, so that keeping it is a choice.</param>
/// <param name="OldType">The data type in the old version.</param>
/// <param name="NewType">The data type in the new version.</param>
/// <param name="Range">What the limits of the new version leave, for a value outside of them.</param>
/// <param name="Rule">The rule that applies to it.</param>
/// <param name="Mapping">The PDO or SRDO mapping parameter whose entries can only be decided together.</param>
/// <param name="IsDefaultOnly">Whether only the default of the new version can be chosen: it has no place for the mapping this belongs to.</param>
/// <param name="IsDefaultCalculated">Whether <paramref name="NewDefault"/> is a signature that is right in the new version: chosen, it is calculated for the new parameters.</param>
public sealed record MigrationItem(
    MigrationOutcome Outcome,
    ParameterAddress? Source,
    ParameterAddress? Target,
    string Name,
    string? OldValue = null,
    bool IsConfigured = false,
    string? OldDefault = null,
    string? NewDefault = null,
    string? Kept = null,
    bool CanKeep = false,
    ushort? OldType = null,
    ushort? NewType = null,
    string? Range = null,
    MigrationRule? Rule = null,
    ushort? Mapping = null,
    bool IsDefaultOnly = false,
    bool IsDefaultCalculated = false)
{
    /// <summary>Whether somebody has to say which value the new configuration gets.</summary>
    public bool NeedsDecision => Outcome is MigrationOutcome.DefaultChanged or MigrationOutcome.OutOfRange or MigrationOutcome.DataTypeChanged
        or MigrationOutcome.MappingBroken or MigrationOutcome.RuleFailed;

    /// <summary>Whether the value the node has is lost.</summary>
    public bool IsLost => Outcome is MigrationOutcome.Removed or MigrationOutcome.ReadOnly or MigrationOutcome.ConfirmationDropped;

    /// <summary>
    /// Whether another item is the same question, so that a decision about one stands for the other. The
    /// rule does not count: what it does to the value is in <see cref="Kept"/>.
    /// </summary>
    /// <param name="other">The other item.</param>
    public bool AsksSameAs(MigrationItem other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return this with { Rule = other.Rule } == other;
    }

    /// <summary>The value the new configuration gets.</summary>
    /// <param name="decision">What was decided; only asked for where <see cref="NeedsDecision"/>.</param>
    /// <returns><see langword="null"/> for none, while the decision is open, and for a signature, which is calculated at the end.</returns>
    public string? NewValue(MigrationDecision? decision) => Outcome switch
    {
        MigrationOutcome.Unchanged or MigrationOutcome.ByRule => Kept,
        MigrationOutcome.New or MigrationOutcome.ReadOnly or MigrationOutcome.ConfirmationDropped => NewDefault,
        MigrationOutcome.Removed or MigrationOutcome.Recalculated => null,
        _ => decision is null ? null : Decided(decision),
    };

    /// <summary><c>0x2100:01</c>; for one that moved also where it is now.</summary>
    public string Address => Source is { } from && Target is { } to && from != to ? $"{from} → {to}" : $"{Source ?? Target}";

    private string? Decided(MigrationDecision decision) => decision.Choice switch
    {
        MigrationChoice.Keep => Kept,
        MigrationChoice.NewDefault => IsDefaultCalculated ? null : NewDefault,
        _ => decision.Value,
    };
}

/// <summary>What became of a signature that was to be calculated.</summary>
/// <param name="Item">The signature.</param>
/// <param name="IsCalculated">Whether it is that of the new parameters.</param>
/// <param name="Value">What the new configuration has for it; <see langword="null"/> for nothing.</param>
/// <param name="MissingValues">The parameters without a usable value it could not be calculated for.</param>
public sealed record MigratedSignature(MigrationItem Item, bool IsCalculated, string? Value, IReadOnlyList<ParameterAddress> MissingValues)
{
    /// <summary><c>0x13FF:01</c>, and in brackets the parameters that are missing.</summary>
    public string Address => MissingValues.Count == 0 ? $"{Item.Target}" : $"{Item.Target} ({string.Join(", ", MissingValues)})";
}

/// <summary>Where the value of a parameter comes from that somebody had to decide about.</summary>
public enum MigrationChoice
{
    /// <summary>The value the node has now.</summary>
    Keep,

    /// <summary>The default of the new version.</summary>
    NewDefault,

    /// <summary>One that was typed.</summary>
    Other,
}

/// <summary>What was decided about one parameter.</summary>
/// <param name="Choice">Where the value comes from.</param>
/// <param name="Value">The value for <see cref="MigrationChoice.Other"/>.</param>
public sealed record MigrationDecision(MigrationChoice Choice, string? Value = null);

/// <summary>Something to know about the migration as a whole.</summary>
public enum MigrationNoteKind
{
    /// <summary>There is no old EDS; the defaults are those the DCF has.</summary>
    NoOldDataSheet,

    /// <summary>The old EDS describes another device (vendor or product number) than the DCF.</summary>
    OldOfOtherDevice,

    /// <summary>The new EDS describes another device (vendor or product number) than the DCF.</summary>
    NewOfOtherDevice,

    /// <summary>The new version does not support the bit rate of the node.</summary>
    BitRateNotSupported,

    /// <summary>The new version does not have the modules that are plugged into the node.</summary>
    ModulesDropped,

    /// <summary>An XDC has values at the parameters of its application process, which are not taken over.</summary>
    ParameterValuesDropped,

    /// <summary>A rule is about an object the DCF does not have.</summary>
    RuleWithoutSource,

    /// <summary>A rule moves an object to a place the new version does not have.</summary>
    RuleWithoutTarget,
}

/// <summary>A note with what it is about.</summary>
/// <param name="Kind">The note.</param>
/// <param name="Detail">The bit rate or the object; empty where there is nothing to name.</param>
public sealed record MigrationNote(MigrationNoteKind Kind, string Detail = "");
