using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Migration;

/// <summary>A file that is not one of migration rules, or cannot be read or written.</summary>
/// <param name="message">What is wrong with it, in English.</param>
/// <param name="innerException">The cause.</param>
public sealed class MigrationRuleFileException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Reads and writes the rules for the step from one version of a device to the next: a JSON file to be
/// kept beside the new device description (docs/decisions/0039-dcf-migration.md).
/// </summary>
public static class MigrationRuleFile
{
    /// <summary>What the name of such a file ends with.</summary>
    public const string Extension = ".migration.json";

    private const int Version = 1;

    private static readonly MigrationJsonContext Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

        // Notes are written as they are typed; the file is no web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

        // The file is written anew with every rule. What is not understood would be lost, and a rule
        // that is only half understood would give wrong values.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    });

    /// <summary>Where the rules for the step to a device description are looked for: beside it, under its name.</summary>
    /// <param name="devicePath">The path of the new device description.</param>
    public static string PathFor(string devicePath) => Path.ChangeExtension(devicePath, null) + Extension;

    /// <summary>The rules that are kept beside a device description.</summary>
    /// <param name="newSheet">The description of the new version.</param>
    /// <returns>The path; <see langword="null"/> when there is no such file.</returns>
    public static string? Find(DeviceDocument newSheet)
    {
        ArgumentNullException.ThrowIfNull(newSheet);
        return newSheet.FilePath is { } device && PathFor(device) is var path && File.Exists(path) ? path : null;
    }

    /// <summary>Reads the rules of a file.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="MigrationRuleFileException">The file cannot be read, or holds something else.</exception>
    public static IReadOnlyList<MigrationRule> Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new MigrationRuleFileException(ex.Message, ex);
        }
    }

    /// <summary>Reads the rules from the text of a file.</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="MigrationRuleFileException">The text holds something else.</exception>
    public static IReadOnlyList<MigrationRule> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        MigrationFileModel model;
        try
        {
            model = JsonSerializer.Deserialize(text, Json.MigrationFileModel) ?? throw new MigrationRuleFileException("The file is empty.");
        }
        catch (JsonException ex)
        {
            throw new MigrationRuleFileException(ex.Message, ex);
        }

        if (model.DcfMigration != Version)
        {
            throw new MigrationRuleFileException($"\"dcfMigration\" is {model.DcfMigration}; this version reads {Version}.");
        }

        MigrationRule[] rules = [.. model.Rules.Select(Read)];
        if (rules.GroupBy(r => r.Object).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new MigrationRuleFileException($"There are two rules for {twice.Key}.");
        }

        return rules.Where(r => r.MovedTo is not null).GroupBy(r => r.MovedTo).FirstOrDefault(g => g.Count() > 1) is { } crowded
            ? throw new MigrationRuleFileException($"Two rules move an object to {crowded.Key}.")
            : rules;
    }

    /// <summary>Writes rules as the text of a file, in the order of the objects.</summary>
    /// <param name="rules">The rules.</param>
    public static string Render(IReadOnlyList<MigrationRule> rules)
        => JsonSerializer.Serialize(
            new MigrationFileModel(Version, [.. rules.OrderBy(r => r.Object).Select(r => new MigrationRuleModel(r.Object.ToString())
            {
                MovedTo = r.MovedTo?.ToString(),
                Factor = r.Factor,
                Offset = r.Offset,
                Values = r.Values.Count == 0 ? null : [.. r.Values.Select(v => new ValueReplacementModel(v.From, v.To))],
                Note = r.Note.Length == 0 ? null : r.Note,
            })]),
            Json.MigrationFileModel) + "\n";

    /// <summary>
    /// Puts <paramref name="rule"/> into a file in place of the one it has for the same object, or takes
    /// that one out when the rule says nothing. The file is read again right before, so that what
    /// someone else added to it meanwhile is kept.
    /// </summary>
    /// <param name="path">The file; one that does not exist yet starts empty.</param>
    /// <param name="rule">The rule.</param>
    /// <returns>The rules the file has now.</returns>
    /// <exception cref="MigrationRuleFileException">The file cannot be read or written, or would hold rules that contradict each other.</exception>
    public static async Task<IReadOnlyList<MigrationRule>> PutAsync(string path, MigrationRule rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(rule);
        IEnumerable<MigrationRule> others = (File.Exists(path) ? Read(path) : []).Where(r => r.Object != rule.Object);
        string text = Render([.. others, .. rule.IsEmpty ? Array.Empty<MigrationRule>() : [rule]]);

        // What is written can be read again.
        IReadOnlyList<MigrationRule> rules = Parse(text);
        try
        {
            await ReportFile.WriteAsync(path, text).ConfigureAwait(false);
            return rules;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new MigrationRuleFileException(ex.Message, ex);
        }
    }

    private static MigrationRule Read(MigrationRuleModel? rule)
    {
        if (rule is null || rule.Values?.Any(v => v is null) == true)
        {
            throw new MigrationRuleFileException("A rule or a value is null.");
        }

        var read = new MigrationRule(
            Address(rule.Object),
            rule.MovedTo is { } target ? Address(target) : null,
            rule.Factor,
            rule.Offset,
            [.. (rule.Values ?? []).Select(v => new ValueReplacement(v.From, v.To))],
            rule.Note ?? string.Empty);
        return read.IsEmpty ? throw new MigrationRuleFileException($"The rule for {read.Object} says nothing.")
            : read.Values.Any(v => string.IsNullOrWhiteSpace(v.From) || string.IsNullOrWhiteSpace(v.To))
                ? throw new MigrationRuleFileException($"A value of the rule for {read.Object} is empty.")
            : read.Factor == 0 ? throw new MigrationRuleFileException($"The factor of the rule for {read.Object} is 0.")
            : read;
    }

    private static ParameterAddress Address(string text)
        => ParameterAddress.TryParse(text, out ParameterAddress address)
            ? address
            : throw new MigrationRuleFileException($"\"{text}\" is no object, such as \"0x2100:01\".");
}

internal sealed record MigrationFileModel(
    [property: JsonRequired] int DcfMigration,
    [property: JsonRequired] IReadOnlyList<MigrationRuleModel> Rules);

internal sealed record MigrationRuleModel([property: JsonRequired] string Object)
{
    public string? MovedTo { get; init; }

    [JsonConverter(typeof(ExactDecimalConverter))]
    public decimal? Factor { get; init; }

    [JsonConverter(typeof(ExactDecimalConverter))]
    public decimal? Offset { get; init; }

    public IReadOnlyList<ValueReplacementModel>? Values { get; init; }

    public string? Note { get; init; }
}

internal sealed record ValueReplacementModel(
    [property: JsonRequired] string From,
    [property: JsonRequired] string To);

// Refuses a number that would be rounded, instead of reading another one.
internal sealed class ExactDecimalConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.TokenType == JsonTokenType.Number
            ? Encoding.UTF8.GetString(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan)
            : throw new JsonException("A factor or an offset is no number.");
        return reader.TryGetDecimal(out decimal number) && MigrationRule.IsExact(text, number)
            ? number
            : throw new JsonException($"The number {text} is too large or has more than 28 decimal places.");
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value);
}

[JsonSerializable(typeof(MigrationFileModel))]
internal sealed partial class MigrationJsonContext : JsonSerializerContext;
