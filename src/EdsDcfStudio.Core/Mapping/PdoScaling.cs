using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// What a file says about the value of an object beyond its bits: how it is scaled, and its
/// engineering unit. An XDD or XDC has a parameter for that, and CiA 311 calculates
/// <c>(value + offset) * multiplier</c>. In every format a device profile can have objects for unit
/// and prefix (<see cref="ProfileScaling"/>).
/// </summary>
/// <remarks>
/// The multiplier of the <c>unit</c> element is not part of that formula, and the standard does not
/// say what it is applied to. It is passed on and not calculated with (ADR 0044).
/// </remarks>
public sealed record PdoScaling
{
    private PdoScaling(string? offset, string? multiplier, ApUnit? unit)
    {
        (OffsetText, MultiplierText, Unit) = (offset, multiplier, unit);
        IsReadable = TryReadFactor(offset, 0, out decimal added) & TryReadFactor(multiplier, 1, out decimal factor) && factor != 0;
        (Offset, Multiplier) = IsReadable ? (added, factor) : (0, 1);
    }

    /// <summary>A scaling out of the objects of a device profile.</summary>
    /// <param name="multiplier">The prefix and the decimal digits as a factor.</param>
    /// <param name="symbol">The unit without its prefix; empty when there is none.</param>
    /// <param name="source">The objects it was read from.</param>
    internal PdoScaling(decimal multiplier, string symbol, string source)
        => (IsReadable, Multiplier, Symbol, Source) = (true, multiplier, symbol, source);

    /// <summary>The objects that state unit and prefix; <see langword="null"/> when a parameter of an XDD does.</summary>
    public string? Source { get; }

    /// <summary>The offset as the file has it; <see langword="null"/> when it has none.</summary>
    public string? OffsetText { get; }

    /// <summary>The multiplier as the file has it; <see langword="null"/> when it has none.</summary>
    public string? MultiplierText { get; }

    // The unit by its symbol, which is the same in every language.
    private string? Symbol { get; }

    // Within CiA 311 a missing multiplier is 1. Beside the prefix of a device profile it says nothing.
    internal bool IsSilentBeside(PdoScaling other) => Source is null && !IsStated && other.Source is not null;

    internal bool IsStated => !string.IsNullOrWhiteSpace(OffsetText) || !string.IsNullOrWhiteSpace(MultiplierText) || Unit is not null;

    /// <summary>The unit of a parameter; <see langword="null"/> when that names none.</summary>
    public ApUnit? Unit { get; }

    /// <summary><see langword="false"/> when offset or multiplier is no number, or the multiplier is zero.</summary>
    public bool IsReadable { get; }

    /// <summary>What is added to the raw value; zero when the file does not say.</summary>
    public decimal Offset { get; }

    /// <summary>What the sum is multiplied by; one when the file does not say.</summary>
    public decimal Multiplier { get; }

    /// <summary>Whether the engineering value is another number than the raw one.</summary>
    public bool Changes => Offset != 0 || Multiplier != 1;

    /// <summary>
    /// The scaling of the parameter an object or sub-object refers to with <c>uniqueIDRef</c>. What
    /// the parameter leaves open is taken from its template.
    /// </summary>
    /// <param name="document">The document with the parameters.</param>
    /// <param name="uniqueIdRef">The reference of the object.</param>
    /// <returns><see langword="null"/> when there is no such parameter. An EDS or DCF never has one.</returns>
    public static PdoScaling? Of(DeviceDocument document, string? uniqueIdRef)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrEmpty(uniqueIdRef)
            || document.ApplicationProcess is not { } process
            || process.ParameterList.Find(p => p.UniqueId == uniqueIdRef) is not { } parameter)
        {
            return null;
        }

        (string? offset, string? multiplier, ApUnit? unit, string? next) = (parameter.Offset, parameter.Multiplier, parameter.Unit, parameter.TemplateIdRef);
        HashSet<string> seen = [];
        while (next is not null && seen.Add(next) && process.TemplateList?.ParameterTemplates.Find(t => t.UniqueId == next) is { } template)
        {
            offset ??= template.Offset;
            multiplier ??= template.Multiplier;
            unit ??= template.Unit;
            next = template.TemplateIdRef;
        }

        return new PdoScaling(offset, multiplier, unit);
    }

    /// <summary>
    /// The engineering value; <see langword="null"/> when the scaling cannot be read, or the number is
    /// too large or too small to be calculated with 28 digits, or is none.
    /// </summary>
    /// <param name="value">The raw value.</param>
    public decimal? Apply(PdoValue value)
    {
        if (!IsReadable || !decimal.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal raw) || (raw == 0 && !value.IsZero))
        {
            return null;
        }

        try
        {
            decimal sum = raw + Offset;
            decimal scaled = sum * Multiplier;
            return scaled == 0 && sum != 0 ? null : scaled;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>Reads an engineering value as it is typed, with a point or a comma.</summary>
    /// <param name="signal">The object it is for.</param>
    /// <param name="text">The text.</param>
    /// <param name="value">The raw value that comes closest, when the text is a number that fits.</param>
    public PdoValueError TryParse(PdoSignal signal, string? text, out PdoValue value)
    {
        ArgumentNullException.ThrowIfNull(signal);
        value = default;
        if (!decimal.TryParse((text ?? string.Empty).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal typed))
        {
            return PdoValueError.NotANumber;
        }

        try
        {
            decimal raw = (typed / Multiplier) - Offset;
            return signal.TryParse(Write(signal.Kind == PdoValueKind.Real ? raw : decimal.Round(raw, MidpointRounding.AwayFromZero)), out value);
        }
        catch (OverflowException)
        {
            return PdoValueError.OutOfRange;
        }
    }

    /// <summary>
    /// The engineering value that was put in place of the typed one, because no whole number stands for
    /// that; <see langword="null"/> when it was taken as it is. A REAL is always rounded somewhere, and
    /// too little to speak of.
    /// </summary>
    /// <param name="text">The text that <see cref="TryParse"/> read.</param>
    /// <param name="value">The raw value it gave.</param>
    public decimal? RoundedTo(string text, PdoValue value)
    {
        ArgumentNullException.ThrowIfNull(text);
        return value.Kind != PdoValueKind.Real
            && Apply(value) is { } scaled
            && scaled != decimal.Parse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture)
            ? scaled
            : null;
    }

    /// <summary>A number as text: with a point, without zeros at the end and without an exponent.</summary>
    /// <param name="number">The number.</param>
    public static string Write(decimal number) => number.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>
    /// The name of the unit: in <paramref name="language"/>, else in English, else the first one, else
    /// the address of its definition. Empty when the file has none.
    /// </summary>
    /// <param name="language">A language such as <c>de</c>.</param>
    public string UnitIn(string language)
    {
        if (Unit is null)
        {
            return Symbol ?? string.Empty;
        }

        ApLabel? label = Unit.LabelGroup.Labels.Find(l => LanguageOf(l) == language);
        return (label?.Text ?? Unit.LabelGroup.GetDisplayName() ?? Unit.UnitUri ?? string.Empty).Trim();
    }

    /// <summary>
    /// Whether the two name different units. Labels are compared in a language both have, else the
    /// addresses of the definitions. A unit that only one of them names is not another one.
    /// </summary>
    /// <param name="other">The other scaling.</param>
    public bool HasOtherUnitThan(PdoScaling other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Symbol is { Length: > 0 } || other.Symbol is { Length: > 0 })
        {
            string[] names = Names(this);
            string[] otherNames = Names(other);
            return names.Length > 0 && otherNames.Length > 0 && !names.Intersect(otherNames).Any();
        }

        if (Unit is null || other.Unit is null)
        {
            return false;
        }

        (ApLabel Left, ApLabel Right)[] shared =
        [
            .. Unit.LabelGroup.Labels.Join(other.Unit.LabelGroup.Labels, LanguageOf, LanguageOf, (left, right) => (left, right)),
        ];
        return shared.Length > 0
            ? !shared.Any(s => s.Left.Text.Trim() == s.Right.Text.Trim())
            : Unit.UnitUri is { } uri && other.Unit.UnitUri is { } otherUri && uri != otherUri;
    }

    private static string[] Names(PdoScaling scaling)
        => scaling.Symbol is { Length: > 0 } symbol ? [symbol] : [.. scaling.Unit?.LabelGroup.Labels.Select(l => l.Text.Trim()) ?? []];

    private static string LanguageOf(ApLabel label) => label.Lang.Split('-')[0].ToLowerInvariant();

    private static bool TryReadFactor(string? text, decimal otherwise, out decimal factor)
    {
        factor = otherwise;
        return string.IsNullOrWhiteSpace(text) || decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out factor);
    }
}
