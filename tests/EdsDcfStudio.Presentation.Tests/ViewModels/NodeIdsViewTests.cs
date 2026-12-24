using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The <c>$NODEID</c> formulas for every node-ID, and the warning about those that fail with the node-ID of a DCF.</summary>
public sealed class NodeIdsViewTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // The configured object 0x2000 of the DCF is an UNSIGNED8 whose default no longer fits from node-ID 16 on.
    private async Task<Harness> OpenDcfAsync()
    {
        string path = Path.Join(_files.Directory, "narrow.dcf");
        string text = (await File.ReadAllTextAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        string changed = text
            .Replace("DefaultValue=0\nPDOMapping=0\nParameterValue=500", "DefaultValue=$NODEID+0xFFF0\nPDOMapping=0\nParameterValue=0xFFF5", StringComparison.Ordinal);
        changed.Should().NotBe(text);
        await File.WriteAllTextAsync(path, changed, TestContext.Current.CancellationToken);
        var harness = new Harness(documents: new DeviceDocumentService(new FrozenTime()));
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    private static ObjectEntryViewModel Narrow(Harness harness)
        => harness.Document.Entries.Single(e => e.DefaultValue == "$NODEID+0xFFF0");

    private static void SetNodeId(Harness harness, string text)
    {
        CommissioningFieldViewModel field = harness.Document.NodeIdField;
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    [Fact]
    public async Task A_new_node_id_names_the_formulas_that_have_no_result_any_more()
    {
        Harness harness = await OpenDcfAsync();
        DocumentViewModel document = harness.Document;
        string address = NodeIdText.Address(Narrow(harness).Index, Narrow(harness).SubIndex);
        document.HasNodeIdWarning.Should().BeFalse();

        SetNodeId(harness, "20");

        Narrow(harness).Value.Should().Be("0xFFF5", "there is no number to give it");
        harness.Main.StatusText.Should().StartWith("Node-ID changed to 20.").And.EndWith($"Formulas that no longer have a valid result: 1 ({address}).");
        document.NodeIdWarning.Should().Contain("node-ID 20").And.Contain(address);

        // Already without a result before: the status line has nothing new to say, the warning stays.
        SetNodeId(harness, "21");
        harness.Main.StatusText.Should().NotContain("no longer");
        document.NodeIdWarning.Should().Contain("node-ID 21");

        document.Undo();
        document.Undo();
        document.HasNodeIdWarning.Should().BeFalse();
        harness.Main.StatusText.Should().StartWith("Node-ID changed to 5.").And.NotContain("no longer");

        document.Redo();
        harness.Main.StatusText.Should().Contain(address);
    }

    [Fact]
    public async Task The_warning_follows_the_formula_and_the_language_and_leads_to_the_view()
    {
        Harness harness = await OpenDcfAsync();
        DocumentViewModel document = harness.Document;
        SetNodeId(harness, "20");

        harness.Main.Settings.SelectedLanguage = harness.Main.Settings.Languages.Single(l => l.Tag == "de");
        document.NodeIdWarning.Should().StartWith("$NODEID-Formeln ohne gültiges Ergebnis");

        document.OpenNodeIdsCommand.Execute(null);
        document.ShowNodeIds.Should().BeTrue();

        document.GoTo(Narrow(harness).Index, Narrow(harness).SubIndex);
        ObjectFieldViewModel field = Narrow(harness).DefaultValueField;
        field.BeginEdit();
        field.EditText = "$NODEID+0x10";
        field.Commit().Should().BeTrue();

        document.HasNodeIdWarning.Should().BeFalse();
        document.NodeIds!.Rows.Should().NotContain(r => r.HasProblems);
    }

    [Fact]
    public async Task The_view_lists_the_formulas_with_problems_first()
    {
        Harness harness = await OpenDcfAsync();
        DocumentViewModel document = harness.Document;

        document.ShowNodeIds = true;

        NodeIdRowViewModel row = document.NodeIds!.Rows[0];
        (row.Keyword, row.Expression).Should().Be(("DefaultValue", "$NODEID+0xFFF0"));
        row.Span.Should().Be("Node 1: 0xFFF1 · Node 127: –");
        row.Problems.Should().Equal("Node-ID 16–127: the result does not fit the data type UNSIGNED16.");
        document.NodeIds.Summary.Should().EndWith("With problems: 1.");
        row.ToString().Should().Contain(row.Address).And.Contain(row.Problems[0]);

        document.NodeIds.SelectedRow = row;
        (document.SelectedEntry!.Index, document.SelectedEntry.SubIndex).Should().Be((Narrow(harness).Index, Narrow(harness).SubIndex));
    }

    [Fact]
    public async Task The_chosen_formula_of_an_entry_stays_chosen_after_an_edit()
    {
        Harness harness = await OpenDcfAsync();
        DocumentViewModel document = harness.Document;
        ObjectEntryViewModel entry = Narrow(harness);
        document.GoTo(entry.Index, entry.SubIndex);
        entry.HighLimitField.BeginEdit();
        entry.HighLimitField.EditText = "$NODEID+0xFFF0";
        entry.HighLimitField.Commit().Should().BeTrue();
        document.ShowNodeIds = true;
        document.NodeIds!.SelectedRow = document.NodeIds.Rows.Single(r => r.Keyword == "HighLimit");

        SetNodeId(harness, "6");

        document.NodeIds.SelectedRow!.Keyword.Should().Be("HighLimit");
        document.NodeIds.Rows.Should().Contain(document.NodeIds.SelectedRow);
    }

    [Fact]
    public async Task Only_one_of_the_panes_shows()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        DocumentViewModel document = harness.Document;

        foreach (Action<bool> show in new Action<bool>[] { v => document.ShowSource = v, v => document.ShowPdos = v, v => document.ShowProfile = v })
        {
            document.ShowNodeIds = true;
            (document.ShowSource, document.ShowPdos, document.ShowProfile, document.ShowOverview).Should().Be((false, false, false, false));
            document.NodeIdsReplaceOverview.Should().BeTrue();
            show(true);
            document.ShowNodeIds.Should().BeFalse();
        }
    }

    [Fact]
    public async Task A_file_without_formulas_says_so()
    {
        string path = Path.Join(_files.Directory, "plain.eds");
        await File.WriteAllTextAsync(
            path,
            (await File.ReadAllTextAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken)).Replace("$NODEID+", string.Empty, StringComparison.OrdinalIgnoreCase),
            TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);

        harness.Document.ShowNodeIds = true;

        harness.Document.NodeIds!.HasRows.Should().BeFalse();
        harness.Document.NodeIds.Summary.Should().Be("No value in this file uses $NODEID.");
    }

    [Fact]
    public void Node_ids_that_follow_one_another_are_drawn_together()
    {
        NodeIdText.Ranges([1, 2, 3, 5, 7, 8]).Should().Be("1–3, 5, 7–8");
        NodeIdText.Ranges([9]).Should().Be("9");
    }
}
