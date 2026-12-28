using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The objects the device profile requires and allows, beside the object dictionary.</summary>
public sealed class ProfileViewTests
{
    private static Harness New(string id = "cia402")
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel form = harness.Main.NewDevice!;
        form.SelectedTemplate = form.Templates.First(t => t.Template.Id == id);
        form.VendorName = "Vendor";
        form.CreateCommand.Execute(null);
        harness.Document.ShowProfile = true;
        return harness;
    }

    private static void Remove(Harness harness, params ushort[] indexes)
    {
        foreach (ushort index in indexes)
        {
            harness.Document.GoTo(index, null).Should().BeTrue();
            harness.Document.Run(StructureAction.Remove);
        }
    }

    private static ProfileViewModel Profile(Harness harness) => harness.Document.ProfileObjects!;

    private static ProfileObjectViewModel Row(Harness harness, string index)
        => Profile(harness).Rows.OfType<ProfileObjectViewModel>().Single(r => r.IndexText == index);

    private static IEnumerable<(string, string)> Groups(Harness harness)
        => Profile(harness).Rows.OfType<ProfileGroupViewModel>().Select(g => (g.Title, g.Count));

    [Fact]
    public void Only_one_of_source_PDOs_and_profile_shows()
    {
        DocumentViewModel document = New().Document;
        (document.ShowOverview, (document.PaneInCentre && document.ShowProfile), document.PaneBesideTable).Should().Be((false, true, false));

        document.ShowPdos = true;
        document.ShowProfile.Should().BeFalse();
        document.ShowProfile = true;
        document.ShowPdos.Should().BeFalse();
        document.ShowSource = true;
        document.ShowProfile.Should().BeFalse();
        document.ShowProfile = true;
        document.ShowSource.Should().BeFalse();

        document.IsTableView = true;
        ((document.PaneInCentre && document.ShowProfile), document.PaneBesideTable).Should().Be((false, true));
        document.IsTableView = false;
        document.ShowProfile = false;
        document.ShowOverview.Should().BeTrue();
    }

    [Fact]
    public void A_complete_device_lacks_nothing()
    {
        Harness harness = New();

        Profile(harness).HasMissing.Should().BeFalse();
        Profile(harness).Summary.Should().StartWith("CiA 402: no required object is missing");
        Groups(harness).Select(g => g.Item1).Should().Equal("Required", "Optional");
        Row(harness, "0x6040").Should().Match<ProfileObjectViewModel>(r => r.IsPresent && !r.CanAdd);
    }

    [Fact]
    public void A_removed_object_is_missing_at_once_and_comes_back_from_the_template()
    {
        Harness harness = New();
        Remove(harness, 0x6041);

        Profile(harness).HasMissing.Should().BeTrue();
        Profile(harness).Summary.Should().Contain("1 of ");
        Groups(harness).First().Should().Be(("Missing", "1"));
        Row(harness, "0x6041").Should().Match<ProfileObjectViewModel>(r => r.IsMissing && r.CanAdd && r.Name.Length > 0);

        Row(harness, "0x6041").AddCommand!.Execute(null);

        Profile(harness).HasMissing.Should().BeFalse();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6041");
        harness.Document.History.UndoDescription!(harness.Localizer).Should().Be("Insert objects from CiA 402");

        harness.Document.Undo();
        Profile(harness).HasMissing.Should().BeTrue();
    }

    [Fact]
    public void All_missing_objects_are_added_in_one_step()
    {
        Harness harness = New();
        Remove(harness, 0x6040, 0x6041);
        ProfileGroupViewModel missing = Profile(harness).Rows.OfType<ProfileGroupViewModel>().First();
        (missing.HasAddAll, missing.AddAllText).Should().Be((true, "Add 2"));

        missing.AddAllCommand!.Execute(null);

        Profile(harness).HasMissing.Should().BeFalse();
        harness.Document.Undo();
        Groups(harness).First().Should().Be(("Missing", "2"));
    }

    [Fact]
    public void An_object_no_template_has_opens_the_form_with_its_index()
    {
        Harness harness = New("cia401");
        Profile(harness).Rows.OfType<ProfileGroupViewModel>().Single(g => g.CanExpand).ToggleCommand!.Execute(null);
        ProfileObjectViewModel row = Profile(harness).Rows.OfType<ProfileObjectViewModel>().First(r => r.CanAdd && r.Name.Length == 0);

        row.AddCommand!.Execute(null);

        harness.Document.StructureForm!.IndexText.Should().Be(row.IndexText);
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public void Optional_objects_show_when_asked_for_and_stay_shown()
    {
        Harness harness = New();
        ProfileGroupViewModel optional = Profile(harness).Rows.OfType<ProfileGroupViewModel>().Last();
        (optional.CanExpand, optional.IsExpanded, Profile(harness).Rows[^1]).Should().Be((true, false, optional));

        optional.ToggleCommand!.Execute(null);
        Profile(harness).Rows[^1].IsObject.Should().BeTrue();

        Remove(harness, 0x6041);
        Profile(harness).Rows.OfType<ProfileGroupViewModel>().Last().IsExpanded.Should().BeTrue();
    }

    [Fact]
    public void The_selection_goes_both_ways()
    {
        Harness harness = New();

        Profile(harness).SelectedRow = Row(harness, "0x6040");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6040");

        harness.Document.GoTo(0x6041, null);
        Profile(harness).SelectedRow.Should().BeSameAs(Row(harness, "0x6041"));

        harness.Document.GoTo(0x1000, null);
        Profile(harness).SelectedRow.Should().BeNull();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1000");
    }

    [Fact]
    public void A_change_made_while_the_view_was_hidden_is_in_it()
    {
        Harness harness = New();
        harness.Document.ShowProfile = false;
        Remove(harness, 0x6041);

        harness.Document.ShowProfile = true;

        Profile(harness).HasMissing.Should().BeTrue();
    }

    [Fact]
    public void A_device_without_a_known_profile_says_which_are_known()
    {
        Harness harness = New("cia301");

        Profile(harness).HasRows.Should().BeFalse();
        Profile(harness).Summary.Should().Contain("401, 402, 404, 406, 408");
    }

    [Fact]
    public async Task An_XDD_shows_what_is_missing_and_takes_it_from_a_template()
    {
        using var files = new TempFiles();
        EdsDcfNet.Models.ElectronicDataSheet sheet = DeviceTemplates.All.Single(t => t.Id == "cia402").ReadDocument().DataSheet!;
        sheet.ObjectDictionary.OptionalObjects.Remove(0x6040);
        sheet.ObjectDictionary.Objects.Remove(0x6040);
        string path = Path.Join(files.Directory, "drive.xdd");
        await EdsDcfNet.CanOpenFile.Xdd.WriteFileAsync(sheet, path, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        harness.Document.ShowProfile = true;

        Profile(harness).Summary.Should().StartWith("CiA 402: 1 of ");
        harness.Document.Issues.Should().ContainSingle(i => i.Code == "PRF001");

        Row(harness, "0x6040").AddCommand!.Execute(null);

        Profile(harness).HasMissing.Should().BeFalse();
        harness.Document.Issues.Should().NotContain(i => i.Code == "PRF001");
        await harness.Main.SaveCommand.ExecuteAsync(null);
        EdsDcfNet.CanOpenFile.Xdd.ReadFile(path).ObjectDictionary.Objects.Should().ContainKey(0x6040);
    }

    [Fact]
    public void The_texts_follow_the_language()
    {
        Harness harness = New();
        harness.Main.Settings.SelectedLanguage = harness.Main.Settings.Languages.Single(l => l.Tag == "de");

        Groups(harness).Select(g => g.Item1).Should().Equal("Pflicht", "Optional");
        Profile(harness).Summary.Should().StartWith("CiA 402: kein Pflichtobjekt fehlt");
    }
}
