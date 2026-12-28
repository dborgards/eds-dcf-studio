using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class IdentityViewModelTests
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

        doc.IsTableView = true; // The overview reads the identity again when it comes back.
        doc.IsTableView = false;
        var preview = doc.Identity;
        preview.Choices.Select(c => c.Name).Should().Equal("VendorNumber", "ProductNumber");
        preview.ApplyCommand.CanExecute(null).Should().BeFalse();
        preview.ApplyCommand.Execute(null);
        doc.IsModified.Should().BeFalse("nothing is chosen");
        preview.Rows[0].ToString().Should().Contain("VendorNumber").And.Contain("Mismatch");
        preview.Choices[0].SelectedIndex = 1;
        preview.Choices[1].SelectedIndex = 2;
        preview.ApplyCommand.CanExecute(null).Should().BeTrue();
        preview.Choices[1].Options[2].Should().Contain(configured ? "ParameterValue" : "DefaultValue");
        model.DeviceInfo.VendorNumber.Should().Be(1);
        preview.ApplyCommand.Execute(null);
        preview.ApplyCommand.Execute(null); // Of the state before the change: does nothing.
        model.DeviceInfo.VendorNumber.Should().Be(7);
        doc.History.Position.Should().Be(1);
        doc.Identity.Rows.Take(2).Should().OnlyContain(r => r.State == "Match" && !r.Alert);
        doc.History.Undo().Should().BeTrue();
        model.DeviceInfo.VendorNumber.Should().Be(1);
        (configured ? entries[2].ParameterValue : entries[2].DefaultValue).Should().Be("9");
        doc.History.Redo().Should().BeTrue();
        doc.Identity.CanSynchronize.Should().BeFalse();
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
        var view = harness.Document.Identity;
        view.CanSynchronize.Should().BeFalse();
        view.ApplyCommand.Execute(null);
        harness.Document.IsModified.Should().BeFalse();
    }
}
