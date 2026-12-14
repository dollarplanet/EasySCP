using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;

namespace EasySCP.Localization;

/// <summary>
/// Application-wide translation catalog. String resources are embedded JSON
/// files, one per language, and are exposed both to XAML (through a merged
/// resource dictionary) and to C# (through the indexer/Format API).
/// </summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    private const string FallbackCulture = "en";

    private readonly Dictionary<string, Dictionary<string, string>> _catalogs;
    private ResourceDictionary? _activeDictionary;
    private LanguageOption _currentLanguage;

    private LocalizationService()
    {
        Languages =
        [
            new("en", "English"),
            new("id", "Indonesia"),
            new("zh", "中文"),
            new("uk", "Українська"),
            new("th", "ไทย"),
            new("vi", "Tiếng Việt"),
            new("ja", "日本語")
        ];

        _catalogs = LoadCatalogs(Languages);
        _currentLanguage = Languages[0];
    }

    public static LocalizationService Instance { get; } = new();

    public IReadOnlyList<LanguageOption> Languages { get; }

    public LanguageOption CurrentLanguage => _currentLanguage;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    public string this[string key] => Lookup(key);

    public void SetLanguage(string? code)
    {
        var language = Languages.FirstOrDefault(candidate =>
                           string.Equals(candidate.Code, code, StringComparison.OrdinalIgnoreCase))
                       ?? Languages[0];

        if (string.Equals(language.Code, _currentLanguage.Code, StringComparison.Ordinal))
        {
            return;
        }

        _currentLanguage = language;

        try
        {
            var culture = CultureInfo.GetCultureInfo(language.Code);
            CultureInfo.CurrentUICulture = culture;
        }
        catch (CultureNotFoundException)
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        }

        ApplyResources();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string Format(string key, params object?[] args)
    {
        var template = Lookup(key);
        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>
    /// Mirrors the active catalog into Avalonia resources so XAML can use
    /// <c>{DynamicResource Key}</c>. Safe to call before Avalonia is ready.
    /// </summary>
    public void ApplyResources()
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        if (_activeDictionary is not null)
        {
            application.Resources.MergedDictionaries.Remove(_activeDictionary);
        }

        var dictionary = new ResourceDictionary();
        foreach (var pair in _catalogs[_currentLanguage.Code])
        {
            dictionary[pair.Key] = pair.Value;
        }

        application.Resources.MergedDictionaries.Add(dictionary);
        _activeDictionary = dictionary;
    }

    private string Lookup(string key)
    {
        if (_catalogs.TryGetValue(_currentLanguage.Code, out var catalog) &&
            catalog.TryGetValue(key, out var value))
        {
            return value;
        }

        if (_catalogs.TryGetValue(FallbackCulture, out var fallback) &&
            fallback.TryGetValue(key, out var fallbackValue))
        {
            return fallbackValue;
        }

        return key;
    }

    private static Dictionary<string, Dictionary<string, string>> LoadCatalogs(
        IReadOnlyList<LanguageOption> languages)
    {
        var assembly = typeof(LocalizationService).Assembly;
        var resourceNames = assembly.GetManifestResourceNames();
        var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var language in languages)
        {
            var suffix = $".{language.Code}.json";
            var resourceName = resourceNames.FirstOrDefault(name =>
                name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            var catalog = new Dictionary<string, string>(StringComparer.Ordinal);
            if (resourceName is not null)
            {
                try
                {
                    using var stream = assembly.GetManifestResourceStream(resourceName);
                    if (stream is not null)
                    {
                        using var reader = new StreamReader(stream);
                        var json = reader.ReadToEnd();
                        catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                                  ?? new Dictionary<string, string>(StringComparer.Ordinal);
                    }
                }
                catch (Exception)
                {
                    // A malformed catalog falls back to English at lookup time.
                    catalog = new Dictionary<string, string>(StringComparer.Ordinal);
                }
            }

            catalogs[language.Code] = catalog;
        }

        return catalogs;
    }
}
