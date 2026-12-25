using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Where the elements of an XDD or XDC text are: the lines of each <c>CANopenObject</c> and
/// <c>CANopenSubObject</c>, and the line of what a path of the model names. This is what
/// <see cref="SourceMap"/> knows about XML; the text is read once.
/// </summary>
/// <remarks>
/// The same elements count as for the reader of EdsDcfNet: of two profile bodies, objects or
/// sub-objects with the same address the last one. Element names are compared without their namespace.
/// </remarks>
internal sealed partial class XmlSourceLines
{
    // How the lists of the application process are written: the element around the items, if there is one, and the items.
    private static readonly Dictionary<string, (string? List, string Item)> Lists = new(StringComparer.Ordinal)
    {
        ["ParameterList"] = ("parameterList", "parameter"),
        ["ParameterGroupList"] = ("parameterGroupList", "parameterGroup"),
        ["SubGroups"] = (null, "parameterGroup"),
        ["FunctionTypeList"] = ("functionTypeList", "functionType"),
        ["FunctionInstances"] = (null, "functionInstance"),
        ["Arrays"] = (null, "array"),
        ["Structs"] = (null, "struct"),
        ["Enums"] = (null, "enum"),
        ["Derived"] = (null, "derived"),
        ["VarDeclarations"] = (null, "varDeclaration"),
        ["InputVars"] = ("inputVars", "varDeclaration"),
        ["OutputVars"] = ("outputVars", "varDeclaration"),
        ["ConfigVars"] = ("configVars", "varDeclaration"),
        ["ParameterTemplates"] = (null, "parameterTemplate"),
        ["AllowedValuesTemplates"] = (null, "allowedValuesTemplate"),
    };

    // The keys of [DeviceInfo] that CiA 311 writes as elements of DeviceIdentity.
    private static readonly Dictionary<string, string> IdentityElements = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VendorName"] = "vendorName",
        ["VendorNumber"] = "vendorID",
        ["ProductName"] = "productName",
        ["ProductNumber"] = "productID",
        ["OrderCode"] = "orderNumber",
        ["RevisionNumber"] = "version",
    };

    // The keys of [DeviceInfo] and [FileInfo] whose attribute has another name; the others differ in case only.
    private static readonly Dictionary<string, string> OtherNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CreatedBy"] = "fileCreator",
        ["SimpleBootUpSlave"] = "bootUpSlave",
        ["SimpleBootUpMaster"] = "bootUpMaster",
        ["LSS_Supported"] = "layerSettingServiceSlave",
        ["LssSupported"] = "layerSettingServiceSlave",
        ["DynamicChannelsSupported"] = "dynamicChannels",
    };

    private readonly Element? _device;
    private readonly Element? _network;
    private readonly Element? _objectList;
    private readonly Dictionary<SourceObject, Element> _objects = [];

    // The innermost object of each line; null for a line that several objects share.
    private readonly Dictionary<int, SourceObject?> _owners = [];

    private XmlSourceLines(Element root)
    {
        foreach (Element body in root.All("ISO15745Profile").SelectMany(p => p.All("ProfileBody")))
        {
            string type = body.Value("type") ?? string.Empty;
            if (type.Contains("ProfileBody_Device_CANopen", StringComparison.OrdinalIgnoreCase))
            {
                _device = body;
            }
            else if (type.Contains("ProfileBody_CommunicationNetwork_CANopen", StringComparison.OrdinalIgnoreCase))
            {
                _network = body;
            }
        }

        _objectList = _network?.First("ApplicationLayers")?.First("CANopenObjectList");
        foreach (Element item in _objectList?.All("CANopenObject") ?? [])
        {
            if (TryParseHex(item.Value("index"), out ushort index))
            {
                Add(item, index);
            }
        }
    }

    /// <summary>Reads XDD or XDC text; <see langword="null"/> when it is not well-formed XML.</summary>
    public static XmlSourceLines? Parse(string text)
    {
        try
        {
            return new XmlSourceLines(Read(text));
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The first and last line of the element of an object or sub-object; for a sub-object without one, those of its object.</summary>
    public bool TryGetLines(ushort index, byte? subIndex, out int firstLine, out int lastLine)
    {
        Element? found = _objects.GetValueOrDefault(new SourceObject(index, subIndex)) ?? _objects.GetValueOrDefault(new SourceObject(index, null));
        firstLine = found?.Line ?? 0;
        lastLine = found?.LastLine ?? 0;
        return found is not null;
    }

    /// <summary>The object or sub-object whose element <paramref name="line"/> belongs to.</summary>
    public bool TryGetObject(int line, out SourceObject address)
    {
        SourceObject? owner = _owners.GetValueOrDefault(line);
        address = owner ?? default;
        return owner is not null;
    }

    /// <summary>
    /// The line of what <paramref name="path"/> names: the attribute or element that holds the value
    /// or, when the file has none, the element it belongs in.
    /// </summary>
    /// <returns><see langword="null"/> for a path without a counterpart in the file.</returns>
    public int? LineOf(string path)
    {
        if (ObjectPath.TryParse(path, out ushort index, out byte? subIndex))
        {
            return LineOfObject(index, subIndex, path[(path.LastIndexOf(']') + 1)..].TrimStart('.'));
        }

        string[] parts = path.Split('.');
        string key = parts.Length > 1 ? parts[1] : string.Empty;
        return parts[0] switch
        {
            "ObjectDictionary" => _objectList?.Line,
            "FileInfo" => (_device ?? _network) is { } body ? body.LineOfAttribute(OtherNames.GetValueOrDefault(key, key)) ?? body.LineOfAttribute("file" + key) ?? body.Line : null,
            "DeviceInfo" => LineOfDeviceInfo(key),
            "DeviceCommissioning" => LineOfCommissioning(key),
            "ApplicationProcess" when _device?.First("ApplicationProcess") is { } process => LineInApplicationProcess(process, parts.Skip(1)),
            _ => null,
        };
    }

    private int? LineOfObject(ushort index, byte? subIndex, string property)
    {
        if (_objects.TryGetValue(new SourceObject(index, subIndex), out Element? item))
        {
            string attribute = property switch
            {
                "ParameterName" => "name",
                "ParameterValue" => "actualValue",
                _ => property,
            };
            return item.LineOfAttribute(attribute) ?? item.Line;
        }

        // What the file does not have belongs into its object, or into the list of the objects.
        return (_objects.GetValueOrDefault(new SourceObject(index, null)) ?? _objectList)?.Line;
    }

    private int? LineOfDeviceInfo(string key)
    {
        if (!IdentityElements.TryGetValue(key, out string? name))
        {
            string attribute = OtherNames.GetValueOrDefault(key, key);
            Element[] features = _network?.First("NetworkManagement") is { } management
                ? [.. management.All("CANopenGeneralFeatures"), .. management.All("CANopenMasterFeatures")]
                : [];
            return features.Select(f => f.LineOfAttribute(attribute)).FirstOrDefault(line => line is not null);
        }

        Element? identity = _device?.First("DeviceIdentity");
        // Of the versions, the firmware's is the revision number.
        Element? value = identity?.All(name).FirstOrDefault(e => name != "version" || e.Value("versionType")?.Trim() == "FW");
        return (value ?? identity ?? _device)?.Line;
    }

    private int? LineOfCommissioning(string key)
    {
        Element? management = _network?.First("NetworkManagement");
        if (management?.First("deviceCommissioning") is not { } commissioning)
        {
            return (management ?? _network)?.Line;
        }

        string attribute = key switch
        {
            "Baudrate" => "actualBaudRate",
            "NetNumber" => "networkNumber",
            _ => key,
        };
        return commissioning.LineOfAttribute(attribute) ?? commissioning.Line;
    }

    // Follows the path as far as the file has a counterpart for it.
    private static int LineInApplicationProcess(Element process, IEnumerable<string> steps)
    {
        Element current = process;
        foreach (string step in steps)
        {
            Match indexed = IndexedStep().Match(step);
            Element? next = indexed.Success ? Item(current, indexed.Groups["name"].Value, indexed.Groups["index"].Value) : current.First(step);
            if (next is null)
            {
                return current.LineOfAttribute(step) ?? current.Line;
            }

            current = next;
        }

        return current.Line;
    }

    private static Element? Item(Element parent, string name, string index)
        => Lists.TryGetValue(name, out (string? List, string Item) list)
            ? (list.List is null ? [parent] : parent.All(list.List)).SelectMany(e => e.All(list.Item)).ElementAtOrDefault(int.Parse(index, NumberStyles.None, CultureInfo.InvariantCulture))
            : null;

    private void Add(Element item, ushort index)
    {
        var address = new SourceObject(index, null);
        _objects[address] = item;
        for (int line = item.Line; line <= item.LastLine; line++)
        {
            _owners[line] = _owners.ContainsKey(line) ? null : address;
        }

        // A line with the head of the object, or with several of its sub-objects, is the object's.
        HashSet<int> taken = [item.Line];
        foreach (Element sub in item.All("CANopenSubObject"))
        {
            if (!TryParseHex(sub.Value("subIndex") ?? "0", out ushort number) || number > byte.MaxValue)
            {
                continue;
            }

            var subAddress = new SourceObject(index, (byte)number);
            _objects[subAddress] = sub;
            for (int line = sub.Line; line <= sub.LastLine; line++)
            {
                if (_owners[line] is not null)
                {
                    _owners[line] = taken.Add(line) ? subAddress : address;
                }
            }
        }
    }

    private static bool TryParseHex(string? text, out ushort number)
    {
        ReadOnlySpan<char> digits = text.AsSpan().Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
        }

        return ushort.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
    }

    // The tree with the lines of elements and attributes. XDocument would know where an element
    // begins, but not where it ends.
    private static Element Read(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var position = (IXmlLineInfo)reader;
        var document = new Element(string.Empty, 0);
        Stack<Element> open = new([document]);
        Element? ended = null;
        while (reader.Read())
        {
            // The node after a tag, white space included, begins where the tag ends: on its last line.
            if (ended is not null)
            {
                ended.LastLine = position.LineNumber;
                ended = null;
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                var element = new Element(reader.LocalName, position.LineNumber);
                open.Peek().Children.Add(element);
                bool isEmpty = reader.IsEmptyElement;
                while (reader.MoveToNextAttribute())
                {
                    element.Attributes.Add((reader.LocalName, reader.Value, position.LineNumber));
                }

                if (isEmpty)
                {
                    ended = element;
                }
                else
                {
                    open.Push(element);
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                ended = open.Pop();
            }
        }

        return document.Children[0];
    }

    [GeneratedRegex(@"^(?<name>\w+)\[(?<index>[0-9]{1,9})\]$", RegexOptions.CultureInvariant)]
    private static partial Regex IndexedStep();

    private sealed class Element(string name, int line)
    {
        public string Name { get; } = name;

        public int Line { get; } = line;

        public int LastLine { get; set; } = line;

        public List<(string Name, string Value, int Line)> Attributes { get; } = [];

        public List<Element> Children { get; } = [];

        public IEnumerable<Element> All(string name) => Children.Where(c => c.Name == name);

        // A step of a path is spelled like the property of the model: AllowedValues for allowedValues.
        public Element? First(string name) => Children.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        public string? Value(string name) => Attributes.FirstOrDefault(a => a.Name == name).Value;

        public int? LineOfAttribute(string name)
            => Attributes.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(a => (int?)a.Line).FirstOrDefault();
    }
}
