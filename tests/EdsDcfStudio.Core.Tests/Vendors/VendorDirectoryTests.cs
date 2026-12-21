using EdsDcfStudio.Core.Vendors;

namespace EdsDcfStudio.Core.Tests.Vendors;

public sealed class VendorDirectoryTests
{
    [Fact]
    public void The_bundled_list_names_the_holder_of_a_vendor_id()
    {
        VendorDirectory list = VendorDirectory.Bundled;

        list.Count.Should().BeGreaterThan(1500);
        list.AsOf.Should().NotBeNull("the day the copy was taken ships with it");
        list.Find(0x00000002).Should().ContainSingle().Which.Company.Should().Be("Beckhoff Automation GmbH");
        list.Find(0x00000003).Should().ContainSingle().Which.Department.Should().Be("IAB");
        list.Find(0x00000002)[0].Department.Should().BeNull();
    }

    [Fact]
    public void A_line_the_list_repeats_counts_once_and_two_holders_of_one_id_are_both_given()
    {
        VendorDirectory list = VendorDirectory.Bundled;

        list.Find(0x00000001).Should().ContainSingle().Which.Company.Should().Be("CiA");
        list.Find(0x0000004B).Select(e => e.Company).Should().HaveCount(2).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void An_id_the_list_lacks_has_no_holder()
    {
        VendorDirectory.Bundled.Find(0xFFFFFFFF).Should().BeEmpty();
        VendorDirectory.Empty.Find(2).Should().BeEmpty();
    }

    [Fact]
    public void The_xml_form_reads_the_same_entries()
    {
        const string Xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <list>
              <vendor id="00000002" company="Beckhoff Automation GmbH">
              </vendor>
              <vendor id="00000003" company="Moeller GmbH" department="IAB"></vendor>
              <vendor company="No id"/>
            </list>
            """;

        VendorDirectory list = VendorDirectory.Parse(Xml);

        list.Count.Should().Be(2);
        list.Find(2).Should().ContainSingle().Which.Should().Be(new VendorEntry(2, "Beckhoff Automation GmbH", null));
        list.Find(3).Should().ContainSingle().Which.Department.Should().Be("IAB");
    }

    [Theory]
    [InlineData("""[{"vendorId":"0000001A","company":"Acme"}]""")]
    [InlineData("""{"data":{"items":[{"id":"0x1A","name":"Acme","extra":{"a":1}}]}}""")]
    [InlineData("""{"vendors":[{"VendorID":26.0e0,"Company":"ignored"},{"vendorId":"1A","companyName":" Acme "}]}""")]
    [InlineData("""<vendors><entry><vendorId>0000001A</vendorId><company>Acme</company></entry></vendors>""")]
    public void A_changed_layout_is_still_read(string text)
    {
        VendorDirectory list = VendorDirectory.Parse(text);

        list.Find(0x1A).Should().ContainSingle().Which.Company.Should().Be("Acme");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a list")]
    [InlineData("""{"vendorIdOwners":[{"vendorId":"00000002","company":"Beck""")]
    [InlineData("<list><vendor id=\"00000002\" company=\"Beckhoff\"></list>")]
    [InlineData("""[{"vendorId":"123456789","company":"Too long"},{"vendorId":"XYZ","company":"No number"},{"vendorId":"00000002","company":" "}]""")]
    [InlineData("<!DOCTYPE list [<!ENTITY a \"b\">]><list><vendor id=\"2\" company=\"&a;\"/></list>")]
    public void Text_that_is_no_list_gives_an_empty_one(string text)
    {
        VendorDirectory.Parse(text).Count.Should().Be(0);
    }

    [Theory]
    [InlineData("Beckhoff Automation GmbH", true)]
    [InlineData("beckhoff", true)]
    [InlineData("Beckhoff Automation GmbH & Co. KG", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("Vector Informatik", false)]
    public void A_vendor_name_fits_when_it_shares_the_company_name(string? name, bool fits)
    {
        VendorDirectory.NameFits(name, VendorDirectory.Bundled.Find(2)).Should().Be(fits);
    }

    [Fact]
    public void Nothing_is_judged_for_an_id_the_list_lacks()
    {
        VendorDirectory.NameFits("Anything", []).Should().BeTrue();
    }
}
