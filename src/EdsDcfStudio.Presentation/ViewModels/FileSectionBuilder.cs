using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Builds the cards of the file overview from a document: one per section the file contains.
/// A section the file does not have, or that has nothing to show, yields no card.
/// </summary>
internal static class FileSectionBuilder
{
    public static IReadOnlyList<FileSectionViewModel> Build(DeviceDocument document, ILocalizer localizer)
    {
        List<FileSectionViewModel> sections = [];
        Add(sections, "File", "Overview_File", "FileInfo", FileRows(document.FileInfo), localizer);
        Add(sections, "Device", "Overview_DeviceDetails", "DeviceInfo", DeviceRows(document.DeviceInfo), localizer);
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
        if (rows.Count > 0)
        {
            sections.Add(new FileSectionViewModel(id, l => l[titleKey], keyword, rows, localizer));
        }
    }

    private static List<FileRowViewModel> FileRows(EdsFileInfo info)
    {
        List<FileRowViewModel> rows = [];
        Text(rows, "File_Name", info.FileName);
        Text(rows, "File_Version", info.FileVersionText ?? info.FileVersion.ToString(CultureInfo.InvariantCulture), true);
        Text(rows, "File_Revision", info.FileRevision.ToString(CultureInfo.InvariantCulture), true);
        Text(rows, "File_EdsVersion", info.EdsVersion, true);
        Text(rows, "File_Description", info.Description);
        Text(rows, "File_CreatedBy", info.CreatedBy);
        Text(rows, "File_Created", When(info.CreationDate, info.CreationTime), true);
        Text(rows, "File_ModifiedBy", info.ModifiedBy);
        Text(rows, "File_Modified", When(info.ModificationDate, info.ModificationTime), true);
        Text(rows, "File_LastEds", info.LastEds);
        return rows;
    }

    private static List<FileRowViewModel> DeviceRows(DeviceInfo info)
    {
        List<FileRowViewModel> rows = [];
        rows.Add(FileRowViewModel.Text("Device_VendorNumber", Hex(info.VendorNumber), true));
        rows.Add(FileRowViewModel.Text("Device_ProductNumber", Hex(info.ProductNumber), true));

        BaudRates rates = info.SupportedBaudRates;
        string[] baud = [.. new (bool Supported, string Text)[]
        {
            (rates.BaudRate10, "10"), (rates.BaudRate20, "20"), (rates.BaudRate50, "50"), (rates.BaudRate100, "100"),
            (rates.BaudRate125, "125"), (rates.BaudRate250, "250"), (rates.BaudRate500, "500"),
            (rates.BaudRate800, "800"), (rates.BaudRate1000, "1000"),
        }.Where(r => r.Supported).Select(r => $"{r.Text} kbit/s")];
        if (baud.Length > 0 || rates.AutoBaudRate)
        {
            rows.Add(FileRowViewModel.Chip("Device_BaudRates", l => rates.AutoBaudRate ? [.. baud, l["Device_AutoBaudRate"]] : baud));
        }

        rows.Add(FileRowViewModel.Keyword("SimpleBootUpMaster", l => YesNo(l, info.SimpleBootUpMaster), false));
        rows.Add(FileRowViewModel.Keyword("SimpleBootUpSlave", l => YesNo(l, info.SimpleBootUpSlave), false));
        rows.Add(FileRowViewModel.Keyword("Granularity", info.Granularity.ToString(CultureInfo.InvariantCulture)));
        rows.Add(FileRowViewModel.Keyword("DynamicChannelsSupported", info.DynamicChannelsSupported.ToString(CultureInfo.InvariantCulture)));
        rows.Add(FileRowViewModel.Keyword("GroupMessaging", l => YesNo(l, info.GroupMessaging), false));
        rows.Add(FileRowViewModel.Keyword("NrOfRXPDO", info.NrOfRxPdo.ToString(CultureInfo.InvariantCulture)));
        rows.Add(FileRowViewModel.Keyword("NrOfTXPDO", info.NrOfTxPdo.ToString(CultureInfo.InvariantCulture)));
        rows.Add(FileRowViewModel.Keyword("LSS_Supported", l => YesNo(l, info.LssSupported), false));
        return rows;
    }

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

    private static void Text(List<FileRowViewModel> rows, string key, string? value, bool isProtocolValue = false)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            rows.Add(FileRowViewModel.Text(key, value, isProtocolValue));
        }
    }

    private static string When(string? date, string? time) => string.Join(' ', new[] { date, time }.Where(v => !string.IsNullOrWhiteSpace(v)));

    private static string Hex(uint value) => $"0x{value:X8}";

    private static string YesNo(ILocalizer localizer, bool value) => localizer[value ? "Overview_Yes" : "Overview_No"];
}
