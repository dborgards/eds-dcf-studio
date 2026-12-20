using EdsDcfNet.Validation;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One finding of the model validation.</summary>
public sealed class ValidationIssueViewModel
{
    public ValidationIssueViewModel(ValidationIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        IsError = issue.Severity == ValidationSeverity.Error;
        Path = issue.Path;
        Message = issue.Message;
        Code = issue.Code;
    }

    public bool IsError { get; }

    public bool IsWarning => !IsError;

    /// <summary>Where in the model the issue is, e.g. <c>ObjectDictionary.Objects[0x1018]</c>.</summary>
    public string Path { get; }

    /// <summary>The validator's message. EdsDcfNet reports these in English.</summary>
    public string Message { get; }

    /// <summary>The stable rule code, if the rule has one.</summary>
    public string? Code { get; }
}
