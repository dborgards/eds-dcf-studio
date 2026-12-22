using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Builds the cards of the file overview from a document: one per section the file contains.
/// A section the file does not have, or that has nothing to show, yields no card.
/// </summary>
internal static class FileSectionBuilder
{
    public static IReadOnlyList<FileSectionViewModel> Build(DeviceDocument document, CardFields fields, ILocalizer localizer)
    {
        List<FileSectionViewModel> sections = [];
        Add(sections, "File", "Overview_File", "FileInfo", FileRows(document.FileInfo, fields, localizer), localizer);
        Add(sections, "Device", "Overview_DeviceDetails", "DeviceInfo", DeviceRows(document.DeviceInfo, fields, localizer), localizer);
        if (document.Commissioning is { } commissioning)
        {
            Add(sections, "Commissioning", "Overview_Commissioning", "DeviceComissioning", CommissioningRows(commissioning, fields), localizer);
        }

        Add(sections, "DummyUsage", "Overview_DummyUsage", "DummyUsage", DummyRows(document.ObjectDictionary), localizer);
        Add(sections, "Comments", "Overview_Comments", "Comments", CommentRows(document.Comments), localizer);
        Add(sections, "Modules", "Overview_Modules", "SupportedModules", ModuleRows(document.SupportedModules), localizer);
        Add(sections, "DynamicChannels", "Overview_DynamicChannels", "DynamicChannels", ChannelRows(document.DynamicChannels), localizer);
        Add(sections, "Tools", "Overview_Tools", "Tools", ToolRows(document.Tools), localizer);

        foreach ((string name, Dictionary<string, string> entries) in document.AdditionalSections)
        {
            List<FileRowViewModel> rows = [.. entries
                .Where(e => !string.IsNullOrWhiteSpace(e.Value))
                .Select(e => FileRowViewModel.Raw(e.Key, e.Value))];
            if (rows.Count > 0)
            {
                string title = name;
                sections.Add(new FileSectionViewModel($"Unknown:{name}", _ => title, name, rows, localizer));
            }
        }

        return sections;
    }

    private static void Add(List<FileSectionViewModel> sections, string id, string titleKey, string keyword, List<FileRowViewModel> rows, ILocalizer localizer)
    {
        if (rows.Exists(r => r.IsVisible))
        {
            sections.Add(new FileSectionViewModel(id, l => l[titleKey], keyword, rows, localizer));
        }
    }

    // The rows that are not editable read the model when they are rendered, so that they can be
    // rendered again after a save without rebuilding the card (see DocumentViewModel.Saved).
    // The file name and the dates are rows from the start, hidden while they are empty: a save
    // writes them, and they must be able to show without the card being rebuilt under an open text box.
    private static List<FileRowViewModel> FileRows(EdsFileInfo info, CardFields fields, ILocalizer localizer)
    {
        List<FileRowViewModel> rows = [];
        rows.Add(FileRowViewModel.Optional("File_Name", _ => info.FileName, localizer));

        // How the bytes of an opened file were read, and with it how they are written back; a new
        // document has no encoding until it is saved, so the row asks each time it is rendered.
        rows.Add(FileRowViewModel.Optional("File_Encoding", l => EncodingText(fields.SourceEncoding(), l), localizer, isProtocolValue: true));
        Editable(rows, "File_Version", fields, FileField.Version, () => info.FileVersionText ?? info.FileVersion.ToString(CultureInfo.InvariantCulture), true);
        Editable(rows, "File_Revision", fields, FileField.Revision, () => info.FileRevision.ToString(CultureInfo.InvariantCulture), true);
        Live(rows, "File_EdsVersion", () => info.EdsVersion, true);
        Editable(rows, "File_Description", fields, FileField.Description, () => info.Description);
        Editable(rows, "File_CreatedBy", fields, FileField.CreatedBy, () => info.CreatedBy);

        // Dates are shown the way the language writes them; the file keeps the format of CiA 306.
        rows.Add(FileRowViewModel.Optional("File_Created", l => FileInfoDate.Display(info.CreationDate, info.CreationTime, l.Culture), localizer));
        Editable(rows, "File_ModifiedBy", fields, FileField.ModifiedBy, () => info.ModifiedBy);
        rows.Add(FileRowViewModel.Optional("File_Modified", l => FileInfoDate.Display(info.ModificationDate, info.ModificationTime, l.Culture), localizer));
        Editable(rows, "File_LastEds", fields, FileField.LastEds, () => info.LastEds);
        return rows;
    }

    // A row the user can fill in is there even when it is empty; the others only with a value.
    private static void Editable(List<FileRowViewModel> rows, string key, CardFields fields, FileField id, Func<string?> value, bool isProtocolValue = false)
    {
        if (fields.Editable(id) is { } field)
        {
            rows.Add(FileRowViewModel.Edit(key, field, isProtocolValue));
        }
        else
        {
            Live(rows, key, value, isProtocolValue);
        }
    }

    private static string? EncodingText(SourceEncoding? encoding, ILocalizer localizer)
    {
        if (encoding is null)
        {
            return null;
        }

        string name = encoding.HasByteOrderMark ? localizer.Format("File_EncodingWithMark", encoding.Name) : encoding.Name;
        return encoding.IsAssumed ? localizer.Format("File_EncodingAssumed", name) : name;
    }

    private static string? VendorHolder(DeviceInfo info, ILocalizer localizer)
    {
        IReadOnlyList<VendorEntry> holders = VendorDirectory.Bundled.Find(info.VendorNumber);
        if (holders.Count == 0)
        {
            return null;
        }

        string names = string.Join(" / ", holders.Select(h => h.Department is null ? h.Company : $"{h.Company}, {h.Department}"));
        return VendorDirectory.NameFits(info.VendorName, holders) ? names : localizer.Format("Device_VendorHolderDiffers", names);
    }

    private static void Live(List<FileRowViewModel> rows, string key, Func<string?> value, bool isProtocolValue = false)
    {
        if (!string.IsNullOrWhiteSpace(value()))
        {
            rows.Add(FileRowViewModel.Text(key, _ => value() ?? string.Empty, isProtocolValue));
        }
    }


    // In a document that can be edited every entry is a row with its editor, also an empty one; the
    // rows of a read-only document are what they always were.
    private static List<FileRowViewModel> DeviceRows(DeviceInfo info, CardFields fields, ILocalizer localizer)
    {
        bool editable = fields.History.IsEditable;
        List<FileRowViewModel> rows = [];
        rows.Add(Identity("Device_VendorNumber", DeviceField.VendorNumber, () => info.VendorNumber));
        // Who holds the vendor-ID according to CiA's list; the row is there from the start and shows
        // while the list knows the number, so that an edit never has to rebuild the card.
        rows.Add(FileRowViewModel.Optional("Device_VendorHolder", l => VendorHolder(info, l), localizer));
        rows.Add(Identity("Device_ProductNumber", DeviceField.ProductNumber, () => info.ProductNumber));

        BaudRates rates = info.SupportedBaudRates;
        if (editable || Rates(rates).Length > 0 || rates.AutoBaudRate)
        {
            FileRowViewModel baud = FileRowViewModel.Chip("Device_BaudRates", l => rates.AutoBaudRate ? [.. Rates(rates), l["Device_AutoBaudRate"]] : Rates(rates));
            if (editable)
            {
                baud.Toggles = [.. Enum.GetValues<DeviceToggle>().Where(t => t <= DeviceToggle.BaudRate1000).Select(fields.Toggle)];
            }

            rows.Add(baud);
        }

        rows.Add(Switch(DeviceToggle.SimpleBootUpMaster, () => info.SimpleBootUpMaster));
        rows.Add(Switch(DeviceToggle.SimpleBootUpSlave, () => info.SimpleBootUpSlave));
        rows.Add(Number(DeviceField.Granularity, () => info.Granularity));
        rows.Add(Number(DeviceField.DynamicChannelsSupported, () => info.DynamicChannelsSupported));
        rows.Add(Switch(DeviceToggle.GroupMessaging, () => info.GroupMessaging));
        rows.Add(Number(DeviceField.NrOfRxPdo, () => info.NrOfRxPdo));
        rows.Add(Number(DeviceField.NrOfTxPdo, () => info.NrOfTxPdo));
        rows.Add(Switch(DeviceToggle.LssSupported, () => info.LssSupported));
        return rows;

        FileRowViewModel Identity(string labelKey, DeviceField id, Func<uint> value)
            => editable
                ? FileRowViewModel.Edit(labelKey, fields.Device(id), true)
                : FileRowViewModel.Text(labelKey, _ => Hex(value()), true);

        FileRowViewModel Number(DeviceField id, Func<int> value)
        {
            DeviceFieldViewModel field = fields.Device(id);
            return editable
                ? FileRowViewModel.EditKeyword(field)
                : FileRowViewModel.Keyword(field.Keyword, _ => value().ToString(CultureInfo.InvariantCulture));
        }

        FileRowViewModel Switch(DeviceToggle id, Func<bool> value)
        {
            DeviceToggleViewModel toggle = fields.Toggle(id);
            FileRowViewModel row = FileRowViewModel.Keyword(toggle.Keyword, l => YesNo(l, value()), false);
            if (editable)
            {
                row.Toggle = toggle;
            }

            return row;
        }
    }

    // The entries of [DeviceComissioning] that the device card does not show. In a document that can
    // be edited each editable one is a row, also while it is empty; the others only with a value.
    private static List<FileRowViewModel> CommissioningRows(DeviceCommissioning commissioning, CardFields fields)
    {
        bool editable = fields.History.IsEditable;
        List<FileRowViewModel> rows = [];
        Field("Dcf_NetworkName", CommissioningField.NetworkName, () => commissioning.NetworkName);
        Field("Dcf_NetNumber", CommissioningField.NetNumber, () => fields.Commissioning(CommissioningField.NetNumber).Text, true);

        if (editable || commissioning.CANopenManager)
        {
            FileRowViewModel manager = FileRowViewModel.Keyword(fields.Manager.Keyword, l => YesNo(l, commissioning.CANopenManager), false);
            if (editable)
            {
                manager.Toggle = fields.Manager;
            }

            rows.Add(manager);
        }

        CommissioningFieldViewModel serial = fields.Commissioning(CommissioningField.LssSerialNumber);
        if (serial.CanEdit)
        {
            rows.Add(FileRowViewModel.EditKeyword(serial));
        }
        else
        {
            Keyword(serial.Keyword, () => serial.Text);
        }

        Keyword("NodeRefd", () => commissioning.NodeRefd);
        Keyword("NetRefd", () => commissioning.NetRefd);
        return rows;

        void Field(string labelKey, CommissioningField id, Func<string?> value, bool isProtocolValue = false)
        {
            if (editable)
            {
                rows.Add(FileRowViewModel.Edit(labelKey, fields.Commissioning(id), isProtocolValue));
            }
            else
            {
                Live(rows, labelKey, value, isProtocolValue);
            }
        }

        void Keyword(string keyword, Func<string?> value)
        {
            if (!string.IsNullOrWhiteSpace(value()))
            {
                rows.Add(FileRowViewModel.Keyword(keyword, _ => value() ?? string.Empty));
            }
        }
    }

    private static string[] Rates(BaudRates rates)
        => [.. new (bool Supported, string Text)[]
        {
            (rates.BaudRate10, "10"), (rates.BaudRate20, "20"), (rates.BaudRate50, "50"), (rates.BaudRate100, "100"),
            (rates.BaudRate125, "125"), (rates.BaudRate250, "250"), (rates.BaudRate500, "500"),
            (rates.BaudRate800, "800"), (rates.BaudRate1000, "1000"),
        }.Where(r => r.Supported).Select(r => $"{r.Text} kbit/s")];

    private static List<FileRowViewModel> DummyRows(EdsDcfNet.Models.ObjectDictionary dictionary)
        => [.. dictionary.DummyUsage
            .OrderBy(d => d.Key)
            .Select(d => FileRowViewModel.Keyword($"Dummy{d.Key:X4}", d.Value ? "1" : "0"))];

    private static List<FileRowViewModel> CommentRows(Comments? comments)
        => comments is null
            ? []
            : [.. comments.CommentLines
                .Where(c => !string.IsNullOrWhiteSpace(c.Value))
                .OrderBy(c => c.Key)
                .Select(c => FileRowViewModel.Keyword($"Line{c.Key}", c.Value, false))];

    private static List<FileRowViewModel> ModuleRows(IReadOnlyList<ModuleInfo> modules)
        => [.. modules.Select(m => FileRowViewModel.Keyword(
            $"M{m.ModuleNumber}",
            string.Join(" · ", new[] { m.ProductName, $"{m.ProductVersion}.{m.ProductRevision}", m.OrderCode }.Where(v => !string.IsNullOrWhiteSpace(v))),
            false))];

    private static List<FileRowViewModel> ChannelRows(DynamicChannels? channels)
    {
        if (channels is null)
        {
            return [];
        }

        List<FileRowViewModel> rows = [];
        int number = 1;
        foreach (DynamicChannelSegment segment in channels.Segments)
        {
            List<string> parts =
            [
                $"Type=0x{segment.Type:X4}",
                $"Dir={segment.Dir.ToString().ToLowerInvariant()}",
                $"Range={segment.Range}",
                $"PPOffset={segment.PPOffset}",
            ];
            if (segment.MaxNumber is { } max)
            {
                parts.Add($"MaxNumber={max}");
            }

            if (segment.BitAlignment is { } bits)
            {
                parts.Add($"BitAlignment={bits}");
            }

            rows.Add(FileRowViewModel.Keyword($"Segment{number++}", string.Join(' ', parts)));
        }

        return rows;
    }

    private static List<FileRowViewModel> ToolRows(IReadOnlyList<ToolInfo> tools)
    {
        List<FileRowViewModel> rows = [];
        foreach (ToolInfo tool in tools)
        {
            if (!string.IsNullOrWhiteSpace(tool.Command))
            {
                rows.Add(FileRowViewModel.Raw(tool.Name, tool.Command));
            }

            foreach (KeyValuePair<string, string> entry in tool.RemainingEntries.Where(e => !string.IsNullOrWhiteSpace(e.Value)))
            {
                rows.Add(FileRowViewModel.Raw($"{tool.Name}.{entry.Key}", entry.Value));
            }
        }

        return rows;
    }


    private static string Hex(uint value) => $"0x{value:X8}";

    private static string YesNo(ILocalizer localizer, bool value) => localizer[value ? "Overview_Yes" : "Overview_No"];
}
