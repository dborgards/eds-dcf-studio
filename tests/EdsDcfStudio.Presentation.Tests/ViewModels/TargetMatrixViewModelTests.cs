using System.Globalization;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class TargetMatrixViewModelTests
{
    [Theory]
    [InlineData("exact", "Target_Exact")]
    [InlineData("examples", "Target_Examples")]
    [InlineData("vendor", "Target_Vendor")]
    public void The_scope_of_the_evidence_is_the_same_for_measured_and_unmeasured_features(string scope, string expected)
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en"));
        var target = new ImportTarget("tool", "Tool", scope == "vendor");
        var measured = new TargetCell("Import", "unknown", [], [new ImportEvidence("base.eds", "match", "", "")]);
        var unmeasured = new TargetCell("PDO", "unknown", [], []);
        var snapshot = new TargetMatrix("base.eds", "EDS", false, null, "1.2.3", DateTimeOffset.UnixEpoch,
            [new TargetRow(target, scope, [measured, unmeasured])]);
        var matrix = new TargetMatrixViewModel(snapshot, localizer, _ => false, (_, _) => { });

        foreach (MatrixCell cell in matrix.Rows[0].Cells)
        {
            matrix.Select(cell);
            matrix.Evidence.Should().StartWith(localizer[expected]);
        }

        matrix.Evidence.Should().Contain(localizer["Target_Unknown"]);
    }
}
