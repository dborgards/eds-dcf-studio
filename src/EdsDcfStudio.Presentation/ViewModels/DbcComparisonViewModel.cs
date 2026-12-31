using System.Globalization;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One difference between a PDO and a DBC file.</summary>
/// <param name="Difference">The difference.</param>
/// <param name="Pdo"><c>TPDO 1</c>.</param>
/// <param name="CanId"><c>0x185</c>.</param>
/// <param name="Object">The object with its name, or the name of the signal that has none; empty for the whole message.</param>
/// <param name="Signals">The names the DBC file has for it.</param>
/// <param name="Text">What is different.</param>
/// <param name="State">Whether it changes a value.</param>
public sealed record DbcDifferenceLine(DbcDifference Difference, string Pdo, string CanId, string Object, string Signals, string Text, string State)
{
    /// <summary>Whether the two read a frame differently.</summary>
    public bool IsDifference => !Difference.IsNote;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(State, Pdo, CanId, Object, Signals, Text);
}

/// <summary>The PDOs of a document beside a DBC file (docs/decisions/0064-compare-with-a-dbc-file.md).</summary>
public sealed class DbcComparisonViewModel
{
    // More of them say no more.
    private const int MaxNames = 4;

    /// <summary>Creates the view model of a finished comparison.</summary>
    /// <param name="comparison">The comparison.</param>
    /// <param name="unreadable">How many parts of the DBC file could not be read.</param>
    /// <param name="document">The name of the device description.</param>
    /// <param name="file">The name of the DBC file.</param>
    /// <param name="localizer">The texts.</param>
    public DbcComparisonViewModel(DbcComparison comparison, int unreadable, string document, string file, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(localizer);
        Title = localizer.Format("DbcCompare_Title", document, file);
        Rows = [.. comparison.Differences.Select(d => LineOf(d, localizer))];
        int notes = comparison.Differences.Count(d => d.IsNote);
        Summary = localizer.Format("DbcCompare_Summary", comparison.ComparedCount, Rows.Count - notes, notes, comparison.OtherMessageCount);
        Unreadable = unreadable == 0 ? string.Empty : localizer.Format("DbcCompare_Unreadable", unreadable);
    }

    /// <summary>What was compared.</summary>
    public string Title { get; }

    /// <summary>How much of what was found.</summary>
    public string Summary { get; }

    /// <summary>That parts of the DBC file are missing in the comparison; empty when none are.</summary>
    public string Unreadable { get; }

    /// <summary>The differences, PDO by PDO.</summary>
    public IReadOnlyList<DbcDifferenceLine> Rows { get; }

    /// <summary>Whether there is a difference or a note.</summary>
    public bool HasRows => Rows.Count > 0;

    private static DbcDifferenceLine LineOf(DbcDifference difference, ILocalizer localizer)
    {
        (Pdo pdo, DbcSignal? own, DbcMessage? message) = (difference.Pdo, difference.Own, difference.Message);
        DbcSignal? other = difference.Signals.FirstOrDefault();
        (string Here, string There) values = difference.Kind switch
        {
            DbcDifferenceKind.Length => (Number((pdo.UsedBits + 7) / 8), Number(message!.Length)),
            DbcDifferenceKind.Type => (TypeOf(own!), TypeOf(other!)),
            DbcDifferenceKind.Scaling or DbcDifferenceKind.ScalingAdded => (Formula(own!), Formula(other!)),
            DbcDifferenceKind.Unit or DbcDifferenceKind.UnitMissing => (own!.Unit, other!.Unit),
            DbcDifferenceKind.Range => (RangeOf(own!), RangeOf(other!)),
            DbcDifferenceKind.Divided => (string.Empty, Number(difference.Signals.Count)),
            DbcDifferenceKind.DividedPartly => (Bits(own!.Bits.Except(difference.Signals.SelectMany(s => s.Bits))), Number(difference.Signals.Count)),
            DbcDifferenceKind.Cycle => (Number(pdo.EventTimer!.Number!.Value), Number(message!.Cycle!.Value)),
            _ => (Bits(own?.Bits ?? []), Bits(difference.Signals.SelectMany(s => s.Bits))),
        };
        return new DbcDifferenceLine(
            difference,
            PdoViewModel.TitleOf(pdo),
            "0x" + pdo.CobId!.Identifier!.Value.ToString(pdo.CobId.IsExtended ? "X8" : "X3", CultureInfo.InvariantCulture),
            own is null ? string.Empty : $"{own.Object!.Address} {own.Label}".TrimEnd(),
            string.Join(", ", difference.Signals.Take(MaxNames).Select(s => s.Name).Concat(difference.Signals.Count > MaxNames ? ["…"] : [])),
            localizer.Format($"DbcDiff_{difference.Kind}", values.Here, values.There),
            localizer[difference.IsNote ? "DbcCompare_Note" : "DbcCompare_Difference"]);
    }

    private static string Number(long number) => number.ToString(CultureInfo.InvariantCulture);

    // The terms of the data types, which are not translated.
    private static string TypeOf(DbcSignal signal) => signal.Kind switch
    {
        PdoValueKind.Real => "REAL",
        PdoValueKind.Signed => "INTEGER",
        _ => "UNSIGNED",
    };

    private static string Formula(DbcSignal signal)
    {
        string offset = signal.Offset == 0 ? string.Empty : $" {(signal.Offset < 0 ? '−' : '+')} {PdoScaling.Write(Math.Abs(signal.Offset))}";
        return $"x × {PdoScaling.Write(signal.Factor)}{offset} {signal.Unit}".TrimEnd();
    }

    private static string RangeOf(DbcSignal signal) => $"{PdoScaling.Write(signal.Low)} … {PdoScaling.Write(signal.High)}";

    // 0–7, 12: a big-endian signal is seldom in one piece.
    private static string Bits(IEnumerable<int> bits)
        => string.Join(", ", bits.Distinct().Order().Select((bit, i) => (Bit: bit, Run: bit - i)).GroupBy(b => b.Run).Select(run =>
        {
            (int first, int last) = (run.First().Bit, run.Last().Bit);
            return first == last ? Number(first) : $"{Number(first)}–{Number(last)}";
        }));
}
