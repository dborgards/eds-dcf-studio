using System.Globalization;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfNet.Utilities;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Checks a DCF against the EDS, or an XDC against the XDD, it is based on (below, DCF and EDS stand for either pair): whether it configures the same device, what it says
/// about the objects that the EDS does not, and whether the configured values keep to the limits of
/// the EDS (docs/decisions/0036-dcf-checked-against-its-eds.md).
/// </summary>
/// <remarks>
/// Only a contradiction is a finding. What the DCF leaves out of an object — tools write default
/// values and limits or do not — is none; names, descriptions and the file information are for the
/// comparison view.
/// </remarks>
public static class DataSheetCheck
{
    /// <summary>An object or sub-object of the DCF is not in the EDS.</summary>
    public const string UnknownObject = "REF001";

    /// <summary>Objects or sub-objects of the EDS are not in the DCF.</summary>
    public const string MissingObject = "REF002";

    /// <summary>Object type or data type are not those of the EDS.</summary>
    public const string OtherType = "REF003";

    /// <summary>Access type or PDO mapping are not those of the EDS.</summary>
    public const string OtherAccess = "REF004";

    /// <summary>Default value or limits are not those of the EDS.</summary>
    public const string OtherValues = "REF005";

    /// <summary>A configured value is outside the limits of the EDS.</summary>
    public const string OutsideLimits = "REF006";

    /// <summary>Vendor or product number are not those of the EDS.</summary>
    public const string OtherDevice = "REF007";

    /// <summary>The revision number is not that of the EDS.</summary>
    public const string OtherRevision = "REF008";

    /// <summary>The EDS does not list the configured bit rate.</summary>
    public const string UnsupportedBitRate = "REF009";

    // The library's rule for a configured value outside the limits of its own file.
    private const string OutsideOwnLimits = "VAL004";

    // The objects a node creates for network variables at run time (CiA 302-4).
    private const ushort FirstDynamicIndex = 0xA000;
    private const ushort LastDynamicIndex = 0xAFFF;

    // How many addresses a message names before it only counts.
    private const int NamedAddresses = 10;

    /// <summary>
    /// The rules, in the form of the library's catalogue: these are the studio's own, because they
    /// cover an XDC against its XDD as well. A library that has rules with <c>REF</c> codes has to mean
    /// the same by them, which a test guards.
    /// </summary>
    public static IReadOnlyList<ValidationRule> Rules { get; } =
    [
        Rule(UnknownObject, IniValidationSeverity.Error, "Object is not in the EDS or XDD the configuration is based on"),
        Rule(MissingObject, IniValidationSeverity.Warning, "Objects of the EDS or XDD are missing in the configuration"),
        Rule(OtherType, IniValidationSeverity.Error, "ObjectType or DataType differs from the EDS or XDD"),
        Rule(OtherAccess, IniValidationSeverity.Warning, "AccessType or PDOMapping differs from the EDS or XDD"),
        Rule(OtherValues, IniValidationSeverity.Warning, "DefaultValue or a limit differs from the EDS or XDD"),
        Rule(OutsideLimits, IniValidationSeverity.Error, "ParameterValue is outside the limits of the EDS or XDD"),
        Rule(OtherDevice, IniValidationSeverity.Error, "The EDS or XDD describes another device"),
        Rule(OtherRevision, IniValidationSeverity.Warning, "The EDS or XDD describes another revision of the device"),
        Rule(UnsupportedBitRate, IniValidationSeverity.Error, "Baudrate is not supported according to the EDS or XDD"),
    ];

    private static ValidationRule Rule(string id, IniValidationSeverity severity, string title) => new(id, severity, title, null, null);

    /// <summary>
    /// What <paramref name="configuration"/> says that <paramref name="dataSheet"/> contradicts. When
    /// the EDS is of another device, that is the only finding: every object would differ.
    /// </summary>
    /// <param name="configuration">A DCF or XDC.</param>
    /// <param name="dataSheet">The EDS or XDD it is based on.</param>
    /// <param name="analysis">The text of the DCF, to give the findings a line.</param>
    public static IReadOnlyList<DocumentFinding> Find(DeviceDocument configuration, DeviceDocument dataSheet, DocumentAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(dataSheet);
        ArgumentNullException.ThrowIfNull(analysis);

        return new Run(configuration, dataSheet, analysis).Find();
    }

    private sealed class Run(DeviceDocument dcf, DeviceDocument eds, DocumentAnalysis analysis)
    {
        private readonly List<DocumentFinding> _findings = [];
        private readonly bool _isXml = !dcf.Format.IsIni();
        private readonly string _commissioning =
            !dcf.Format.IsIni() || analysis.Map.Sections.Any(s => s.Name.Equals("DeviceCommissioning", StringComparison.OrdinalIgnoreCase)) ? "DeviceCommissioning" : "DeviceComissioning";

        // Where the findings of the document itself, as the project configuration leaves them, name a value outside its own limits.
        private readonly HashSet<(ushort Index, byte? SubIndex)> _outsideOwnLimits = [.. analysis.Findings
            .Where(f => f.Code.Equals(OutsideOwnLimits, StringComparison.OrdinalIgnoreCase))
            .Select(f => DocumentFinding.FromText(f, analysis.Map))
            .Where(f => f.ObjectIndex is not null)
            .Select(f => (f.ObjectIndex!.Value, f.SubIndex))];

        private byte? _nodeId;

        public List<DocumentFinding> Find()
        {
            if (!IsSameDevice())
            {
                return _findings;
            }

            byte nodeId = dcf.Commissioning!.NodeId;
            _nodeId = nodeId > 0 && IsStated("NodeID", 127) ? nodeId : null;

            CheckRevision();
            CheckBitRate();
            CheckObjects();
            CheckConfiguredValues();
            return _findings;
        }

        // A number that is 0 or missing says nothing about the device.
        private bool IsSameDevice()
        {
            DeviceInfo configured = dcf.DeviceInfo;
            DeviceInfo described = eds.DeviceInfo;
            Identity("VendorNumber", configured.VendorNumber, described.VendorNumber);
            Identity("ProductNumber", configured.ProductNumber, described.ProductNumber);
            return _findings.Count == 0;

            void Identity(string key, uint own, uint other)
            {
                if (own != 0 && other != 0 && own != other)
                {
                    AddKey(OtherDevice, "DeviceInfo", key, $"{key} is {Hex(own)}, but {Hex(other)} in {eds.FileName}: the {(_isXml ? "XDD" : "EDS")} describes another device. The objects were not compared.");
                }
            }
        }

        private void CheckRevision()
        {
            uint own = dcf.DeviceInfo.RevisionNumber;
            uint other = eds.DeviceInfo.RevisionNumber;
            if (own != 0 && other != 0 && own != other)
            {
                AddKey(OtherRevision, "DeviceInfo", "RevisionNumber", $"RevisionNumber is {Hex(own)}, but {Hex(other)} in {eds.FileName}.");
            }
        }

        private void CheckBitRate()
        {
            ushort rate = dcf.Commissioning!.Baudrate;
            if (rate == 0 || !IsStated("Baudrate", ushort.MaxValue))
            {
                return;
            }

            IReadOnlyList<ushort> supported = DcfFromEds.SupportedBitRates(eds.DeviceInfo.SupportedBaudRates);
            if (supported.Count > 0 && !supported.Contains(rate))
            {
                AddKey(UnsupportedBitRate, _commissioning, "Baudrate", string.Create(CultureInfo.InvariantCulture, $"Baudrate is {rate} kbit/s; {eds.FileName} lists {string.Join(", ", supported)} kbit/s."));
            }
        }

        private void CheckObjects()
        {
            List<string> missing = [];
            foreach (ComparisonEntry entry in ObjectComparison.Compare(eds, dcf, xml: _isXml))
            {
                ushort index = entry.Index!.Value;
                switch (entry.Kind)
                {
                    case DifferenceKind.Added when !IsOfModuleOrDynamic(index):
                        AddObject(UnknownObject, index, entry.SubIndex, $"{entry.Address} is not in {eds.FileName}.");
                        break;
                    case DifferenceKind.Removed when entry.SubIndex is null:
                        missing.Add(entry.Address);
                        break;
                    case DifferenceKind.Changed:
                        CheckAttributes(entry, index);
                        break;
                }
            }

            foreach ((CanOpenObject own, CanOpenObject described) in OnBothSides())
            {
                string[] absent = [.. described.SubObjects.Keys.Except(own.SubObjects.Keys).Order().Select(sub => DocumentFinding.FormatAddress(own.Index, sub))];
                if (absent.Length > 0)
                {
                    AddObject(MissingObject, own.Index, null, Missing(absent));
                }
            }

            // One finding for all of them: there is no object in the DCF to show any of them at.
            if (missing.Count > 0)
            {
                Add(MissingObject, "ObjectDictionary", Missing(missing));
            }
        }

        private IEnumerable<(CanOpenObject Own, CanOpenObject Described)> OnBothSides()
            => dcf.ObjectDictionary.Objects.Values.Join(eds.ObjectDictionary.Objects.Values, own => own.Index, described => described.Index, (own, described) => (own, described));

        private string Missing(IReadOnlyList<string> addresses)
        {
            string named = string.Join(", ", addresses.Take(NamedAddresses));
            string more = addresses.Count > NamedAddresses ? string.Create(CultureInfo.InvariantCulture, $" and {addresses.Count - NamedAddresses} more") : string.Empty;
            return $"In {eds.FileName}, but not in the {(_isXml ? "XDC" : "DCF")}: {named}{more}.";
        }

        // The modules of a modular device and its dynamic channels bring objects the EDS describes elsewhere.
        private bool IsOfModuleOrDynamic(ushort index)
            => eds.SupportedModules.Count > 0
                || (index is >= FirstDynamicIndex and <= LastDynamicIndex && eds.DynamicChannels is { Segments.Count: > 0 });

        private void CheckAttributes(ComparisonEntry entry, ushort index)
        {
            // Left is the EDS. A side that says nothing contradicts nothing.
            AttributeDifference[] stated = [.. entry.Attributes.Where(a => a.Left.Length > 0 && a.Right.Length > 0)];
            Report(OtherType, a => a.Name is "ObjectType" or "DataType");
            Report(OtherAccess, a => a.Name is "AccessType" or "PDOMapping");
            Report(OtherValues, a => a.Name is "DefaultValue" or "LowLimit" or "HighLimit" && !IsEvaluated(a));

            void Report(string code, Func<AttributeDifference, bool> isMeant)
            {
                AttributeDifference[] meant = [.. stated.Where(isMeant)];
                if (meant.Length > 0)
                {
                    AddObject(code, index, entry.SubIndex, $"{string.Join("; ", meant.Select(a => $"{a.Name} is {a.Right}, but {a.Left}"))} in {eds.FileName}.");
                }
            }

            // Some tools write the number a $NODEID expression gives for the node. Without a node-ID, that of any node may be meant.
            bool IsEvaluated(AttributeDifference a)
                => a.Left.Contains("$NODEID", StringComparison.OrdinalIgnoreCase)
                    && !a.Right.Contains("$NODEID", StringComparison.OrdinalIgnoreCase)
                    && (_nodeId is { } known ? IsFor(a, known) : Enumerable.Range(1, 127).Any(id => IsFor(a, (byte)id)));

            bool IsFor(AttributeDifference a, byte nodeId) => ComparedValue.IsValueFor(a.Right, TypeIn(dcf), a.Left, TypeIn(eds), nodeId);

            ushort? TypeIn(DeviceDocument document)
            {
                CanOpenObject owner = document.ObjectDictionary.Objects[index];
                return entry.SubIndex is { } sub ? owner.SubObjects[sub].DataType : owner.DataType;
            }
        }

        private void CheckConfiguredValues()
        {
            foreach ((CanOpenObject own, CanOpenObject described) in OnBothSides())
            {
                if (own.SubObjects.Count == 0)
                {
                    if (described.SubObjects.Count == 0)
                    {
                        Check(own.Index, null, own.ParameterValue, own.DataType, (own.LowLimit, own.HighLimit), described.DataType, (described.LowLimit, described.HighLimit));
                    }

                    continue;
                }

                foreach ((CanOpenSubObject sub, CanOpenSubObject other) in own.SubObjects.Values
                    .Join(described.SubObjects.Values, sub => sub.SubIndex, other => other.SubIndex, (sub, other) => (sub, other)))
                {
                    Check(own.Index, sub.SubIndex, sub.ParameterValue, sub.DataType, ObjectComparison.Limits(own, sub.SubIndex, sub), other.DataType, ObjectComparison.Limits(described, sub.SubIndex, other));
                }
            }

            void Check(ushort index, byte? subIndex, string? value, ushort? type, (string? Low, string? High) own, ushort? typeInEds, (string? Low, string? High) described)
            {
                // One of another type is reported for its type.
                if (string.IsNullOrWhiteSpace(value)
                    || type != typeInEds
                    || ValueLimits.Of(typeInEds, described.Low, described.High, _nodeId) is not { } limits
                    || limits.Allows(value)
                    || IsReportedForItsOwnLimits())
                {
                    return;
                }

                AddObject(OutsideLimits, index, subIndex, $"ParameterValue {value.Trim()} is outside {limits.Range.Replace('\u00A0', ' ')}, the range in {eds.FileName}.");

                // The limits alone do not tell: no rule looks at the values of an XDC, and a project can switch VAL004 off.
                bool IsReportedForItsOwnLimits()
                    => _outsideOwnLimits.Contains((index, subIndex))
                        && ValueLimits.Of(type, own.Low, own.High, _nodeId) is { } ownLimits
                        && !ownLimits.Allows(value);
            }
        }

        private void AddObject(string code, ushort index, byte? subIndex, string message)
        {
            int? line = analysis.Map.TryGetLines(index, subIndex, out int first, out _) ? first : null;
            _findings.Add(Create(code, DocumentFinding.FormatPath(index, subIndex), message, DocumentFinding.FormatAddress(index, subIndex)) with
            {
                ObjectIndex = index,
                SubIndex = subIndex,
                Line = line,
            });
        }

        private void AddKey(string code, string section, string key, string message)
        {
            if (_isXml)
            {
                // An XDC has no sections and keys: the place is the path in the model, as for the model validation.
                Add(code, $"{section}.{key}", message);
                return;
            }

            _findings.Add(Create(code, $"{section}.{key}", message, $"[{section}] {key}") with { Section = section, Key = key, Line = LineOf(section, key) });
        }

        private void Add(string code, string path, string message) => _findings.Add(Create(code, path, message, path));

        private DocumentFinding Create(string code, string path, string message, string location)
            => new(RuleCatalog.Find(code)!.DefaultSeverity == IniValidationSeverity.Error, path, message, code, null, null, null, null, null, null, FindingOrigin.DataSheet, location, false, IsXml: _isXml);

        // The line that gives the key a value; null when none does or the text has no sections (XDC, no text).
        private int? LineOf(string section, string key)
            => analysis.Map.Sections
                .Where(s => s.Name.Equals(section, StringComparison.OrdinalIgnoreCase))
                .SelectMany(s => Enumerable.Range(s.FirstLine, s.LastLine - s.FirstLine + 1))
                .Where(line => analysis.Lines[line - 1].Split('=', 2, StringSplitOptions.TrimEntries) is [var name, { Length: > 0 }] && name.Equals(key, StringComparison.OrdinalIgnoreCase))
                .Select(line => (int?)line)
                .FirstOrDefault();

        // The reader puts a default in the place of a node-ID or bit rate that is missing or no number it can hold, which nobody configured.
        private bool IsStated(string key, uint max)
            => _isXml || analysis.Text is null
                || LineOf(_commissioning, key) is { } line && IsNumber(analysis.Lines[line - 1].Split('=', 2)[1], max);

        private static bool IsNumber(string text, uint max)
        {
            try
            {
                return ValueConverter.ParseInteger(text) <= max;
            }
            catch (Exception ex) when (ex is EdsParseException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        }

        private static string Hex(uint number) => "0x" + number.ToString("X8", CultureInfo.InvariantCulture);
    }
}
