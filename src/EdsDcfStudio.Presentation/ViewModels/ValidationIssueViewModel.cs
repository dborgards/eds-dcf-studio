using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One finding of the model validation.</summary>
public sealed class ValidationIssueViewModel
{
    /// <summary>Creates the view model of a finding.</summary>
    public ValidationIssueViewModel(ValidationIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        IsError = issue.Severity == ValidationSeverity.Error;
        Path = issue.Path;
        Message = issue.Message;
        Code = issue.Code;
        if (ObjectPath.TryParse(issue.Path, out ushort index, out byte? subIndex))
        {
            ObjectIndex = index;
            SubIndex = subIndex;
        }
    }

    /// <summary>The index of the object the finding belongs to; <see langword="null"/> when its path names none.</summary>
    public ushort? ObjectIndex { get; }

    /// <summary>The sub-index, when the finding belongs to a sub-object.</summary>
    public byte? SubIndex { get; }

    public bool IsError { get; }

    public bool IsWarning => !IsError;

    /// <summary>Where in the model the issue is, e.g. <c>ObjectDictionary.Objects[0x1018]</c>.</summary>
    public string Path { get; }

    /// <summary>The validator's message. EdsDcfNet reports these in English.</summary>
    public string Message { get; }

    /// <summary>The stable rule code, if the rule has one.</summary>
    public string? Code { get; }
}
