using EdsDcfNet.Diagnostics;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// A device description opened in the studio: the EdsDcfNet model plus where it came from.
/// </summary>
/// <remarks>
/// The EdsDcfNet model types are the studio's domain model; they are not mapped into a parallel
/// type hierarchy (docs/decisions/0003-edsdcfnet-as-domain-model.md). Exactly one of
/// <see cref="DataSheet"/> and <see cref="Configuration"/> is set.
/// </remarks>
public sealed class DeviceDocument
{
    private DeviceDocument(string? filePath, string fileName, DeviceDescriptionFormat format)
    {
        FilePath = filePath;
        FileName = fileName;
        Format = format;
    }

    /// <summary>Creates a document for a device type description (EDS, XDD) read from a file.</summary>
    /// <param name="filePath">The file the model was read from.</param>
    /// <param name="format">The format of that file.</param>
    /// <param name="dataSheet">The model.</param>
    /// <param name="sourceText">The text the model was read from, when the caller has it; see <see cref="SourceText"/>.</param>
    /// <param name="sourceEncoding">How the file's bytes were decoded; see <see cref="SourceEncoding"/>.</param>
    public static DeviceDocument ForDataSheet(string filePath, DeviceDescriptionFormat format, ElectronicDataSheet dataSheet, string? sourceText = null, SourceEncoding? sourceEncoding = null)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        ArgumentNullException.ThrowIfNull(dataSheet);
        return new DeviceDocument(filePath, Path.GetFileName(filePath), format) { DataSheet = dataSheet, SourceText = sourceText, SourceEncoding = sourceEncoding };
    }

    /// <summary>Creates a document for a configured node (DCF, XDC) read from a file.</summary>
    /// <param name="filePath">The file the model was read from.</param>
    /// <param name="format">The format of that file.</param>
    /// <param name="configuration">The model.</param>
    /// <param name="sourceText">The text the model was read from, when the caller has it; see <see cref="SourceText"/>.</param>
    /// <param name="sourceEncoding">How the file's bytes were decoded; see <see cref="SourceEncoding"/>.</param>
    public static DeviceDocument ForConfiguration(string filePath, DeviceDescriptionFormat format, DeviceConfigurationFile configuration, string? sourceText = null, SourceEncoding? sourceEncoding = null)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        ArgumentNullException.ThrowIfNull(configuration);
        return new DeviceDocument(filePath, Path.GetFileName(filePath), format)
        {
            Configuration = configuration,
            SourceText = sourceText,
            SourceEncoding = sourceEncoding,
            SourceStatesNodeId = StatedNodeId.Of(configuration) is not null,
        };
    }

    /// <summary>Creates a document that exists in memory only and has not been saved yet.</summary>
    /// <param name="suggestedFileName">The name offered when the document is saved for the first time.</param>
    /// <param name="dataSheet">The model.</param>
    /// <param name="format">EDS, or XDD for a converted document.</param>
    public static DeviceDocument ForNewDataSheet(string suggestedFileName, ElectronicDataSheet dataSheet, DeviceDescriptionFormat format = DeviceDescriptionFormat.Eds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedFileName);
        ArgumentNullException.ThrowIfNull(dataSheet);
        return new DeviceDocument(null, suggestedFileName, format) { DataSheet = dataSheet };
    }

    /// <summary>Creates a configuration that exists in memory only and has not been saved yet.</summary>
    /// <param name="suggestedFileName">The name offered when the document is saved for the first time.</param>
    /// <param name="configuration">The model.</param>
    /// <param name="format">DCF, or XDC for a converted document.</param>
    public static DeviceDocument ForNewConfiguration(string suggestedFileName, DeviceConfigurationFile configuration, DeviceDescriptionFormat format = DeviceDescriptionFormat.Dcf)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedFileName);
        ArgumentNullException.ThrowIfNull(configuration);
        return new DeviceDocument(null, suggestedFileName, format) { Configuration = configuration };
    }

    /// <summary>
    /// Full path of the file the document was read from or saved to; <see langword="null"/> for a
    /// new document that has never been saved.
    /// </summary>
    public string? FilePath { get; }

    /// <summary>File name without directory; for a new document, the suggested name.</summary>
    public string FileName { get; }

    /// <summary><see langword="true"/> until the document has been saved for the first time.</summary>
    public bool IsNew => FilePath is null;

    /// <summary>The format the file was read as, or will be written as by default.</summary>
    public DeviceDescriptionFormat Format { get; }

    /// <summary>
    /// For an XDD or XDC made by saving a new document: what the model says that the file has no
    /// place for. A save does not take that for a change it failed to write.
    /// </summary>
    internal IReadOnlySet<string> NotCarried { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Whether <see cref="IDeviceDocumentService.GetPendingText"/> only reads the model, so that it
    /// can run on another thread. For <see cref="NotCarried"/> values it changes the model for a moment.
    /// </summary>
    public bool LeavesModelAlone => NotCarried.Count == 0;

    /// <summary>
    /// How often a change was made on the model to see what it does, and taken back. Nobody hears of
    /// such a change, so whoever reads the model on another thread compares this before and after.
    /// </summary>
    public int Trials { get; private set; }

    internal void NoteTrial() => Trials++;

    /// <summary>
    /// The SHA-256 of the file's bytes when the document was read or last saved, by which a save
    /// notices that somebody else changed the file; <see langword="null"/> for a document that the
    /// service neither read nor saved.
    /// </summary>
    internal byte[]? FileHash { get; set; }

    /// <summary>Whether <see cref="SourceText"/> of a configuration states a node-ID.</summary>
    internal bool SourceStatesNodeId { get; private init; }

    /// <summary>The node-ID the configuration states, 1 to 127; <see langword="null"/> for a device type, and where the file has none.</summary>
    public byte? NodeId => StatedNodeId.Of(Configuration);

    /// <summary>Repairs made while opening the original bytes. A save creates a new document.</summary>
    internal IReadOnlyList<ParseDiagnostic>? ReaderDiagnostics { get; set; }

    /// <summary>The model when the document is an EDS or XDD; otherwise <see langword="null"/>.</summary>
    public ElectronicDataSheet? DataSheet { get; private init; }

    /// <summary>The model when the document is a DCF or XDC; otherwise <see langword="null"/>.</summary>
    public DeviceConfigurationFile? Configuration { get; private init; }

    /// <summary>
    /// The text of the file as it was on disk when the document was read, or when it was saved;
    /// <see langword="null"/> for a new document that has no file yet. The model was read from
    /// this very text, so the two cannot differ.
    /// </summary>
    public string? SourceText { get; private init; }

    /// <summary>
    /// The encoding and byte-order mark of the file the document was read from, which a lossless
    /// save writes again; <see langword="null"/> for a new document, or when the caller gave none.
    /// </summary>
    public SourceEncoding? SourceEncoding { get; private init; }

    /// <summary>The <c>[FileInfo]</c> section.</summary>
    public EdsFileInfo FileInfo => DataSheet?.FileInfo ?? Configuration!.FileInfo;

    /// <summary>The <c>[DeviceInfo]</c> section.</summary>
    public DeviceInfo DeviceInfo => DataSheet?.DeviceInfo ?? Configuration!.DeviceInfo;

    /// <summary>The object dictionary.</summary>
    public EdsDcfNet.Models.ObjectDictionary ObjectDictionary => DataSheet?.ObjectDictionary ?? Configuration!.ObjectDictionary;

    /// <summary>The parameters of the application; only an XDD or XDC has them.</summary>
    public ApplicationProcess? ApplicationProcess => DataSheet is null ? Configuration!.ApplicationProcess : DataSheet.ApplicationProcess;

    /// <summary>The <c>[DeviceComissioning]</c> section; only configurations have one.</summary>
    public DeviceCommissioning? Commissioning => Configuration?.DeviceCommissioning;

    /// <summary>The <c>[Comments]</c> section, when the file has one.</summary>
    public Comments? Comments => DataSheet?.Comments ?? Configuration?.Comments;

    /// <summary>The modules listed in <c>[SupportedModules]</c>.</summary>
    public IReadOnlyList<ModuleInfo> SupportedModules => DataSheet?.SupportedModules ?? Configuration!.SupportedModules;

    /// <summary>The <c>[DynamicChannels]</c> section, when the file has one.</summary>
    public DynamicChannels? DynamicChannels => DataSheet?.DynamicChannels ?? Configuration?.DynamicChannels;

    /// <summary>The tools listed in <c>[Tools]</c>.</summary>
    public IReadOnlyList<ToolInfo> Tools => DataSheet?.Tools ?? Configuration!.Tools;

    /// <summary>Sections the library does not interpret, by section name, with their raw entries.</summary>
    public IReadOnlyDictionary<string, Dictionary<string, string>> AdditionalSections
        => DataSheet?.AdditionalSections ?? Configuration!.AdditionalSections;
}
