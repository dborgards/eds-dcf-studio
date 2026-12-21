using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace EdsDcfStudio.Core.Vendors;

/// <summary>One holder of a CANopen vendor-ID, as CAN in Automation lists it.</summary>
/// <param name="Id">The vendor-ID, the value of <c>VendorNumber</c> and of object 1018h sub 1.</param>
/// <param name="Company">The name of the company.</param>
/// <param name="Department">The department the ID was assigned to, or <see langword="null"/>.</param>
public sealed record VendorEntry(uint Id, string Company, string? Department);

/// <summary>
/// The list of CANopen vendor-IDs that CAN in Automation publishes, to show the holder's name
/// beside a vendor number. The application ships a copy and never fetches one itself.
/// </summary>
/// <remarks>
/// CiA has changed the layout of the list before, so the reader does not expect one: it takes
/// JSON or XML and collects everything that carries an ID and a company name, whatever surrounds it.
/// </remarks>
public sealed class VendorDirectory
{
    private static readonly string[] IdNames = ["vendorId", "vendor-id", "vendor_id", "id"];
    private static readonly string[] CompanyNames = ["company", "companyName", "vendorName", "name"];
    private static readonly string[] DepartmentNames = ["department"];

    private static readonly Lazy<VendorDirectory> BundledList = new(ReadBundled);

    private readonly Dictionary<uint, IReadOnlyList<VendorEntry>> _byId;

    private VendorDirectory(IEnumerable<VendorEntry> entries, DateOnly? asOf)
    {
        // The published list repeats some lines and gives a few IDs to two companies.
        _byId = entries
            .GroupBy(e => e.Id)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<VendorEntry>)[.. g.Distinct()]);
        AsOf = asOf;
    }

    /// <summary>Where the list comes from; shown with it.</summary>
    public static string Source => "https://can-cia.org/services/canopen-vendor-id";

    /// <summary>The copy of the list that ships inside the application.</summary>
    public static VendorDirectory Bundled => BundledList.Value;

    /// <summary>A list without entries.</summary>
    public static VendorDirectory Empty { get; } = new([], null);

    /// <summary>The day the copy was taken from CiA, when that is known.</summary>
    public DateOnly? AsOf { get; }

    /// <summary>The number of vendor-IDs in the list.</summary>
    public int Count => _byId.Count;

    /// <summary>The holders of a vendor-ID: usually one, none for an ID the list lacks.</summary>
    public IReadOnlyList<VendorEntry> Find(uint id) => _byId.TryGetValue(id, out IReadOnlyList<VendorEntry>? found) ? found : [];

    /// <summary>
    /// Whether a vendor name written in a file can be taken for one of the holders: equal, or one
    /// contained in the other, ignoring case. Files rarely repeat the legal form ("GmbH"), so only
    /// a name that shares nothing is a mismatch. A missing name is not judged.
    /// </summary>
    public static bool NameFits(string? vendorName, IReadOnlyList<VendorEntry> holders)
    {
        ArgumentNullException.ThrowIfNull(holders);
        string name = (vendorName ?? string.Empty).Trim();
        if (name.Length == 0 || holders.Count == 0)
        {
            return true;
        }

        return holders.Any(h =>
            h.Company.Contains(name, StringComparison.OrdinalIgnoreCase)
            || name.Contains(h.Company.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Reads a list in CiA's JSON or XML form. Text that is neither, or that holds no entry, gives
    /// an empty list; it never throws for bad content.
    /// </summary>
    public static VendorDirectory Parse(string text, DateOnly? asOf = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<VendorEntry> entries = [];
        string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.StartsWith('<'))
        {
            ReadXml(trimmed, entries);
        }
        else
        {
            ReadJson(trimmed, entries);
        }

        return new VendorDirectory(entries, asOf);
    }

    private static VendorDirectory ReadBundled()
    {
        Assembly assembly = typeof(VendorDirectory).Assembly;
        string prefix = typeof(VendorDirectory).Namespace + ".canopen-vendor-id";
        string list = ReadResource(assembly, prefix + ".json");
        string date = ReadResource(assembly, prefix + ".date").Trim();
        DateOnly? asOf = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            ? day
            : null;
        return Parse(list, asOf);
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"'{name}' is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void ReadJson(string text, List<VendorEntry> entries)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            Collect(document.RootElement, entries, depth: 0);
        }
        catch (JsonException)
        {
            entries.Clear();
        }
    }

    private static void Collect(JsonElement element, List<VendorEntry> entries, int depth)
    {
        if (depth > 16)
        {
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                Collect(item, entries, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            if (Entry(Text(element, IdNames), Text(element, CompanyNames), Text(element, DepartmentNames)) is { } entry)
            {
                entries.Add(entry);
                return;
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                Collect(property.Value, entries, depth + 1);
            }
        }
    }

    private static string? Text(JsonElement element, string[] names)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!Array.Exists(names, n => string.Equals(n, property.Name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            switch (property.Value.ValueKind)
            {
                case JsonValueKind.String:
                    return property.Value.GetString();
                case JsonValueKind.Number:
                    return property.Value.GetRawText();
            }
        }

        return null;
    }

    private static void ReadXml(string text, List<VendorEntry> entries)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var source = new StringReader(text);
            using var reader = XmlReader.Create(source, settings);
            foreach (XElement element in XDocument.Load(reader).Descendants())
            {
                if (Entry(Text(element, IdNames), Text(element, CompanyNames), Text(element, DepartmentNames)) is { } entry)
                {
                    entries.Add(entry);
                }
            }
        }
        catch (XmlException)
        {
            entries.Clear();
        }
    }

    // An attribute, or a child element without children of its own.
    private static string? Text(XElement element, string[] names)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (Array.Exists(names, n => string.Equals(n, attribute.Name.LocalName, StringComparison.OrdinalIgnoreCase)))
            {
                return attribute.Value;
            }
        }

        foreach (XElement child in element.Elements())
        {
            if (!child.HasElements && Array.Exists(names, n => string.Equals(n, child.Name.LocalName, StringComparison.OrdinalIgnoreCase)))
            {
                return child.Value;
            }
        }

        return null;
    }

    // The list writes IDs as eight hexadecimal digits, without a prefix.
    private static VendorEntry? Entry(string? id, string? company, string? department)
    {
        string digits = (id ?? string.Empty).Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
        }

        string name = (company ?? string.Empty).Trim();
        if (digits.Length is 0 or > 8
            || name.Length == 0
            || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            return null;
        }

        string? unit = string.IsNullOrWhiteSpace(department) ? null : department.Trim();
        return new VendorEntry(value, name, unit);
    }
}
