using System.ComponentModel;
using System.Globalization;

namespace Adamantium.Localization;

/// <summary>Base of the classes generated from language files: each string in the application's language, else in a
/// parent language ("ru" for "ru-RU"), else in the table's base language. Tells its bindings when the language
/// changes. A table also implements <see cref="ILanguageTable"/>, which this class reads its strings through.</summary>
public abstract class LocalizedStrings : INotifyPropertyChanged
{
    private PropertyChangedEventHandler _propertyChanged;
    private string _spoken;

    protected LocalizedStrings()
    {
        Languages.Register(this);
    }

    event PropertyChangedEventHandler INotifyPropertyChanged.PropertyChanged
    {
        add => _propertyChanged += value;
        remove => _propertyChanged -= value;
    }

    /// <summary>The string <paramref name="key"/> in the application's language: a translation another assembly gave
    /// the table first, then the table's own.</summary>
    protected string Localized(string key) => Text(key, null);

    /// <summary>The string <paramref name="key"/> with its placeholders filled, in the application's language - in the
    /// case the value it goes by takes, for a string written in cases.</summary>
    protected string Localized(string key, params object[] arguments) =>
        string.Format(Languages.Culture, Text(key, CaseValueOf(key, arguments)), arguments);

    /// <summary>The string <paramref name="key"/> with each placeholder filled by the argument of its name - none fills
    /// it with null - written the way <paramref name="culture"/> writes numbers and dates; false for a key the table
    /// lacks.</summary>
    public bool TryText(string key, IReadOnlyList<PhraseArgument> arguments, CultureInfo culture, out string text)
    {
        var table = (ILanguageTable)this;
        if (!table.Keys.Contains(key))
        {
            text = null;
            return false;
        }

        var names = table.PlaceholdersOf(key);
        var values = new object[names.Count];
        for (var i = 0; i < names.Count; i++)
        {
            values[i] = PhraseArgument.ValueOf(arguments, names[i]);
        }

        text = names.Count == 0
            ? Localized(key)
            : string.Format(culture ?? Languages.Culture, Text(key, CaseValueOf(key, values)), values);
        return true;
    }

    private string Text(string key, object caseValue)
    {
        var translated = Translated(key, caseValue);
        if (translated != null)
        {
            return translated;
        }

        // The table falls back to a language of its own, and that one may be overridden too.
        var spoken = Spoken();
        return Languages.TryTranslate(GetType(), spoken, key, caseValue, out var overridden)
            ? overridden
            : ((ILanguageTable)this).Find(key, spoken, caseValue);
    }

    private string Spoken() => _spoken ??= Answering(Languages.Current);

    // The value that picks the case of a string written in cases: that of its case placeholder - the table's, or
    // that of a translation another assembly gave it. The values are in the order of the string's placeholders.
    private object CaseValueOf(string key, IReadOnlyList<object> values)
    {
        var table = (ILanguageTable)this;
        var placeholder = table.CasePlaceholderOf(key);
        for (var language = Languages.Current;
             placeholder == null && !string.IsNullOrEmpty(language);
             language = ParentOf(language))
        {
            placeholder = Languages.CasePlaceholderOf(GetType(), language, key);
        }

        placeholder ??= Languages.CasePlaceholderOf(GetType(), Spoken(), key);
        if (placeholder == null)
        {
            return null;
        }

        var names = table.PlaceholdersOf(key);
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] == placeholder)
            {
                // The value itself decides, not the way a format writes it.
                return values[i] is FormattedArgument formatted ? formatted.Value : values[i];
            }
        }

        return null;
    }

    internal void OnLanguageChanged()
    {
        _spoken = null;
        _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    // The language the table answers in: the application's, else a parent of it, else the base language.
    private string Answering(string language)
    {
        var languages = ((ILanguageTable)this).Languages;
        for (; !string.IsNullOrEmpty(language); language = ParentOf(language))
        {
            var known = languages.FirstOrDefault(l => string.Equals(l, language, StringComparison.OrdinalIgnoreCase));
            if (known != null)
            {
                return known;
            }
        }

        return languages[0];
    }

    private string Translated(string key, object caseValue)
    {
        for (var language = Languages.Current; !string.IsNullOrEmpty(language); language = ParentOf(language))
        {
            if (Languages.TryTranslate(GetType(), language, key, caseValue, out var translated))
            {
                return translated;
            }
        }

        return null;
    }

    private static string ParentOf(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language).Parent.Name;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
