using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class IdentitySyncTests
{
    [Theory]
    [InlineData("sample-device.eds", false)]
    [InlineData("sample-node.dcf", true)]
    public async Task Mixed_directions_use_one_undo_and_preserve_configured_values(string name, bool configured)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(name));
        var doc = harness.Document;
        var model = doc.Document;
        var entries = model.ObjectDictionary.Objects[0x1018].SubObjects;
        entries[1].DefaultValue = "7";
        if (configured)
        {
            entries[2].ParameterValue = "9";
        }
        else
        {
            entries[2].DefaultValue = "9";
        }

        var preview = harness.Main.InspectDevice()!;
        preview.Choices.Select(c => c.Name).Should().Equal("VendorNumber", "ProductNumber");
        preview.ApplyIdentity().Should().BeFalse();
        preview.Choices[0].SelectedIndex = 1;
        preview.Choices[1].SelectedIndex = 2;
        preview.HasSelection.Should().BeTrue();
        preview.Choices[1].Options[2].Should().Contain(configured ? "ParameterValue" : "DefaultValue");
        model.DeviceInfo.VendorNumber.Should().Be(1);
        preview.ApplyIdentity().Should().BeTrue();
        preview.ApplyIdentity().Should().BeFalse();
        model.DeviceInfo.VendorNumber.Should().Be(7);
        doc.History.Position.Should().Be(1);
        harness.Main.InspectDevice()!.Review.Analysis.Identity.Take(2).Should().OnlyContain(f => f.Status == Assessment.Match);
        doc.History.Undo().Should().BeTrue();
        model.DeviceInfo.VendorNumber.Should().Be(1);
        (configured ? entries[2].ParameterValue : entries[2].DefaultValue).Should().Be("9");
        doc.History.Redo().Should().BeTrue();
        harness.Main.InspectDevice()!.CanSynchronize.Should().BeFalse();
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var service = new DeviceDocumentService();
            string path = Path.Join(folder.FullName, name);
            await service.SaveAsync(model, path, TestContext.Current.CancellationToken);
            var saved = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            saved.DeviceInfo.VendorNumber.Should().Be(7);
            var entry = saved.ObjectDictionary.Objects[0x1018].SubObjects[2];
            (configured ? entry.ParameterValue : entry.DefaultValue).Should().Be("0x00000002");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_review_offers_no_changes()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenReviewCommand.ExecuteAsync(null);
        harness.Document.Document.ObjectDictionary.Objects[0x1018].SubObjects[1].DefaultValue = "7";
        var view = harness.Main.InspectDevice()!;
        view.CanSynchronize.Should().BeFalse();
        view.ApplyIdentity().Should().BeFalse();
    }
}
