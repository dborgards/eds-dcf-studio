using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Repairing a finding with its quick fix.</content>
public sealed partial class DocumentViewModel
{
    private ValidationIssueViewModel CreateIssue(DocumentFinding finding, bool isNew)
        => new(finding, _analysis.Profile)
        {
            IsNewSinceSave = isNew,
            SeekFix = () => FindFix(finding),
            ApplySoughtFix = ApplyFix,
        };

    // None for a document that cannot be changed, and none while the text cannot be produced: the findings of
    // the text are then older than the model.
    private QuickFix? FindFix(DocumentFinding finding)
        => History.IsEditable && !_isTextStale
            ? QuickFixes.Find(Document, finding, _documents, _effectiveOptions, _projectRules)
            : null;

    private void ApplyFix(ValidationIssueViewModel issue)
    {
        // Typed text is applied first; an invalid one stops the action, with its message. What was
        // applied may have changed what the finding is about, so the fix is sought again.
        if (!History.IsEditable || !CommitEditing())
        {
            return;
        }

        EnsureChecked();
        if (FindFix(issue.Finding) is not { } fix)
        {
            return;
        }

        var address = new EntryAddress(fix.Index, fix.SubIndex);
        Execute(fix.Change, Describe(fix), address, address);
    }

    // The text of a fix, on its button and in the history: what it will do, with the values.
    internal static Func<ILocalizer, string> Describe(QuickFix fix)
    {
        string address = DocumentFinding.FormatAddress(fix.Index, fix.SubIndex);
        return fix.Kind switch
        {
            QuickFixKind.RemoveDuplicateEntries => l => l.Format("Fix_ListOnce", address, fix.ObjectList!),
            QuickFixKind.MoveToObjectList => l => l.Format("Fix_MoveToList", address, fix.ObjectList!),
            _ => l => l.Format("Fix_SetValue", fix.Key!, address, fix.Value!),
        };
    }
}
