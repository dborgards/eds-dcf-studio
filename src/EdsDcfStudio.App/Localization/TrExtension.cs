using Avalonia;
using Avalonia.Markup.Xaml;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Localization;

/// <summary>
/// XAML markup extension for UI text: <c>Text="{l:Tr Welcome_Title}"</c>. The text follows the
/// language at run time — no restart, no reloading of views.
/// </summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    /// <summary>The resource key in <c>Strings.resx</c>.</summary>
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
        => new LocalizedText(Localizer.Current, Key).ToBinding();

    /// <summary>The text of one key as a stream: the current value, then one value per language change.</summary>
    private sealed class LocalizedText(ILocalizer localizer, string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            void Push(object? sender, EventArgs e) => observer.OnNext(localizer[key]);

            observer.OnNext(localizer[key]);
            localizer.LanguageChanged += Push;
            return new Subscription(() => localizer.LanguageChanged -= Push);
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
