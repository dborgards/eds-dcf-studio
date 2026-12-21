using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class FindingChangesTests
{
    private static DocumentFinding Finding(string message, ushort? index = 0x2000, bool isError = true, string? code = "VAL003", int? line = 1, string path = "p")
        => new(isError, path, message, code, index, null, line, null, null, null, FindingOrigin.Text, "l", true);

    [Fact]
    public void A_line_that_moved_is_the_same_finding()
        => FindingChanges.Introduced(
                [Finding("Already described (line 14).", line: 14)],
                [Finding("Already described (line 9).", line: 9)])
            .Should().BeEmpty();

    [Fact]
    public void Another_object_severity_code_or_message_is_another_finding()
    {
        DocumentFinding[] current =
        [
            Finding("a", index: 0x2001),
            Finding("a", isError: false),
            Finding("a", code: "VAL001"),
            Finding("b"),
            Finding("a", path: "q"),
        ];

        FindingChanges.Introduced(current, [Finding("a")]).Should().Equal(current);
    }

    [Fact]
    public void Each_saved_finding_stands_for_one_current_finding()
    {
        DocumentFinding first = Finding("a");
        DocumentFinding second = Finding("a", line: 2);

        FindingChanges.Introduced([first, second], [Finding("a")]).Should().ContainSingle().Which.Should().BeSameAs(second);
    }
}
