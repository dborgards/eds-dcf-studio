using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The rule for one parameter, as it is typed.</summary>
public sealed partial class MigrationRuleFormViewModel : ObservableObject
{
    private readonly ParameterAddress _object;
    private readonly ILocalizer _localizer;
    private readonly Func<MigrationRule, Task> _apply;

    // Whether Apply was refused; from then on the messages follow what is typed.
    private bool _refused;

    /// <summary>Creates the form.</summary>
    /// <param name="address">The parameter in the old version.</param>
    /// <param name="rule">The rule it has; <see langword="null"/> for none.</param>
    /// <param name="localizer">Renders the texts.</param>
    /// <param name="apply">Called with the rule; an empty one takes the rule away.</param>
    internal MigrationRuleFormViewModel(ParameterAddress address, MigrationRule? rule, ILocalizer localizer, Func<MigrationRule, Task> apply)
    {
        (_object, _localizer, _apply) = (address, localizer, apply);
        HasRule = rule is not null;
        MovedTo = rule?.MovedTo?.ToString() ?? string.Empty;
        Factor = string.Create(CultureInfo.InvariantCulture, $"{rule?.Factor}");
        Offset = string.Create(CultureInfo.InvariantCulture, $"{rule?.Offset}");
        Values = string.Join("; ", rule?.Values.Select(v => $"{v.From}={v.To}") ?? []);
        Note = rule?.Note ?? string.Empty;
    }

    /// <summary>Whether the parameter has a rule already.</summary>
    public bool HasRule { get; }

    /// <summary>The heading, which names the parameter.</summary>
    public string Title => _localizer.Format("Migrate_RuleTitle", _object);

    /// <summary>Where the parameter is in the new version; empty when it stayed.</summary>
    [ObservableProperty]
    public partial string MovedTo { get; set; }

    /// <summary>What a value is multiplied by.</summary>
    [ObservableProperty]
    public partial string Factor { get; set; }

    /// <summary>What is added after that.</summary>
    [ObservableProperty]
    public partial string Offset { get; set; }

    /// <summary>Values with another meaning, <c>3=5; 4=6</c>.</summary>
    [ObservableProperty]
    public partial string Values { get; set; }

    /// <summary>Why; for the report.</summary>
    [ObservableProperty]
    public partial string Note { get; set; }

    /// <summary>What is wrong with the rule; empty when nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="Error"/> has something to show.</summary>
    public bool HasError => Error.Length > 0;

    internal void Relocalize()
    {
        OnPropertyChanged(nameof(Title));
        ShowError();
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        _refused = true;
        ShowError();
        if (Read(out MigrationRule? rule) is null)
        {
            await _apply(rule!);
        }
    }

    [RelayCommand]
    private Task RemoveAsync() => _apply(new MigrationRule(_object, null, null, null, []));

    partial void OnMovedToChanged(string value) => ShowError();

    partial void OnFactorChanged(string value) => ShowError();

    partial void OnOffsetChanged(string value) => ShowError();

    partial void OnValuesChanged(string value) => ShowError();

    private void ShowError()
    {
        if (_refused)
        {
            Error = Read(out _) is { } key ? _localizer[key] : string.Empty;
        }
    }

    // The key of the message about the first thing that is wrong, or the rule.
    private string? Read(out MigrationRule? rule)
    {
        rule = null;
        ParameterAddress? target = null;
        if (!string.IsNullOrWhiteSpace(MovedTo))
        {
            if (!ParameterAddress.TryParse(MovedTo, out ParameterAddress address))
            {
                return "Migrate_RuleBadAddress";
            }

            target = address;
        }

        if (!TryNumber(Factor, out decimal? factor) || factor == 0 || !TryNumber(Offset, out decimal? offset))
        {
            return "Migrate_RuleBadNumber";
        }

        List<ValueReplacement> values = [];
        foreach (string[] sides in Values.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(pair => pair.Split('=', StringSplitOptions.TrimEntries)))
        {
            if (sides.Length != 2 || sides.Contains(string.Empty))
            {
                return "Migrate_RuleBadValues";
            }

            values.Add(new ValueReplacement(sides[0], sides[1]));
        }

        rule = new MigrationRule(_object, target, factor, offset, values, Note.Trim());
        return rule.IsEmpty ? "Migrate_RuleEmpty" : null;
    }

    // A comma is a decimal point: there are no thousands separators in a factor.
    internal static bool TryNumber(string text, out decimal? number)
    {
        number = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        string plain = text.Trim().Replace(',', '.');
        bool isNumber = decimal.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal read);
        number = read;
        return isNumber && MigrationRule.IsExact(plain, read);
    }
}
