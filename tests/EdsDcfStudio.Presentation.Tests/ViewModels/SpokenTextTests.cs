using System.Reflection;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>What the rows of the lists and trees say to a screen reader (ADR 0030).</summary>
public sealed class SpokenTextTests
{
    private static async Task<Harness> WithNodeAsync()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        return harness;
    }

    [Fact]
    public async Task A_row_of_the_table_says_its_columns_and_leaves_out_the_empty_ones()
    {
        DocumentViewModel document = (await WithNodeAsync()).Document;

        document.Rows.Single(r => r is { IndexText: "0x1018", IsSubObject: false }).ToString().Should().Be("0x1018, Identity Object, RECORD");
        ObjectEntryViewModel heartbeat = document.Rows.Single(r => r.IndexText == "0x1017");
        heartbeat.ToString().Should().StartWith("0x1017, Producer Heartbeat Time, VAR, UNSIGNED16, rw")
            .And.Contain($"Default value: {heartbeat.DefaultValue}");
    }

    [Fact]
    public async Task A_node_of_the_tree_says_its_address_and_name()
    {
        DocumentViewModel document = (await WithNodeAsync()).Document;

        document.Rows.Single(r => r.IndexText == "0x1017").AccessibleName.Should().Be("0x1017, Producer Heartbeat Time");
    }

    [Fact]
    public async Task A_column_says_the_direction_it_is_sorted_in_in_the_chosen_language()
    {
        Harness harness = await WithNodeAsync();
        ObjectTableColumnViewModel index = harness.Document.Columns[0];
        index.ToString().Should().StartWith("Index, ");
        string english = index.ToString();

        index.SortCommand.Execute(null);
        index.ToString().Should().StartWith("Index, ").And.NotBe(english);
        harness.Document.Columns[2].ToString().Should().Be("Name");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        harness.Document.Columns[2].ToString().Should().Be(harness.Document.Columns[2].Title);
        index.ToString().Should().StartWith(index.Title + ", ").And.NotContain("ascending").And.NotContain("descending");
    }

    [Fact]
    public async Task The_palette_announces_the_highlighted_result_or_that_there_is_none()
    {
        CommandPaletteViewModel palette = (await WithNodeAsync()).Main.Palette;
        var announced = new List<string>();
        palette.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CommandPaletteViewModel.Announcement))
            {
                announced.Add(palette.Announcement);
            }
        };
        palette.Open();

        palette.Query = "1017";
        announced.Should().NotBeEmpty();
        announced[^1].Should().StartWith("0x1017, Producer Heartbeat Time");

        palette.Query = "no such thing";
        announced[^1].Should().Be("No matching objects or commands");
    }

    [Fact]
    public async Task A_finding_says_its_severity_which_the_row_shows_by_a_colour()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("pdo-drive.eds"));

        harness.Document.Issues.Should().NotBeEmpty();
        harness.Document.Issues.Should().OnlyContain(i => i.ToString().StartsWith(i.IsError ? "error, " : "warning, ") && i.ToString().EndsWith(i.Message));
    }

    [Fact]
    public async Task An_entry_of_a_PDO_says_the_findings_its_mark_stands_for()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("pdo-drive.eds"));
        harness.Document.ShowPdos = true;
        PdoEntryViewModel[] entries = [.. harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).SelectMany(p => p.Entries)];

        entries.Single(e => e is { Number: "04", Address: "0x6071:00" }).AccessibleName.Should().EndWith(", 1 errors, 0 warnings");
        entries.Where(e => e.Object is { HasFindings: false }).Should().NotBeEmpty().And.OnlyContain(e => !e.AccessibleName.Contains("errors"));
    }

    [Fact]
    public async Task An_object_that_cannot_be_inserted_says_that_it_is_there_already()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel page = harness.Main.InsertForm!;
        page.SelectedSource = page.Sources.First(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));

        InsertObjectViewModel present = page.Objects.First(o => o.IsPresent);
        present.AccessibleName.Should().Be($"{present.IndexText}, {present.Name}, {harness.Localizer["Insert_Present"]}");
        InsertObjectViewModel missing = page.Objects.First(o => !o.IsPresent);
        missing.AccessibleName.Should().Be($"{missing.IndexText}, {missing.Name}");
    }

    // Without one a list says the name of the type for every row.
    [Fact]
    public void Every_kind_of_row_has_a_text_of_its_own()
    {
        Type[] rows =
        [
            typeof(ObjectEntryViewModel), typeof(ObjectTableColumnViewModel), typeof(DocumentViewModel), typeof(PaletteItemViewModel),
            typeof(ValidationIssueViewModel), typeof(ProblemGroupViewModel), typeof(ProblemGroupingOptionViewModel), typeof(SourceLineViewModel),
            typeof(ComparisonRowViewModel), typeof(FolderRowViewModel), typeof(ProfileGroupViewModel), typeof(ProfileObjectViewModel),
            typeof(DeviceTemplateViewModel), typeof(InsertSourceViewModel), typeof(LanguageOptionViewModel), typeof(ThemeOptionViewModel),
        ];

        rows.Should().OnlyContain(t => t.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)!.DeclaringType == t);
    }

    [Fact]
    public void The_keyboard_stops_at_a_heading_of_the_profile_that_can_be_opened()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel form = harness.Main.NewDevice!;
        form.SelectedTemplate = form.Templates.First(t => t.Template.Id == "cia402");
        form.VendorName = "Vendor";
        form.CreateCommand.Execute(null);
        harness.Document.ShowProfile = true;
        ProfileViewModel profile = harness.Document.ProfileObjects!;
        int before = profile.Rows.Count;

        ProfileGroupViewModel[] headings = [.. profile.Rows.OfType<ProfileGroupViewModel>()];
        headings.Should().OnlyContain(g => g.IsReachable == (g.KeyCommand != null)).And.Contain(g => !g.IsReachable);

        headings.Single(g => g.CanExpand).KeyCommand!.Execute(null);
        profile.Rows.Count.Should().BeGreaterThan(before);
    }
}
