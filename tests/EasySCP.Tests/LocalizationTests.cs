using System.Reflection;
using System.Text.Json;
using EasySCP.Localization;

namespace EasySCP.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void EnglishCatalog_IsDefaultAndLoaded()
    {
        Assert.Equal("en", LocalizationService.Instance.CurrentLanguage.Code);
        Assert.Equal("Success", LocalizationService.Instance["Status_Success"]);
        Assert.Equal("VPS profiles: 3", LocalizationService.Instance.Format("Main_CountVps", 3));
    }

    [Fact]
    public void UnknownKey_FallsBackToKeyName()
    {
        Assert.Equal("__missing_key__", LocalizationService.Instance["__missing_key__"]);
    }

    [Fact]
    public void AllLanguageCatalogs_ShareTheSameKeys()
    {
        var catalogs = LoadCatalogs();
        var englishKeys = catalogs["en"].Keys.OrderBy(key => key).ToList();

        foreach (var language in LocalizationService.Instance.Languages)
        {
            Assert.True(catalogs.ContainsKey(language.Code), $"Missing catalog for {language.Code}.");
            var catalog = catalogs[language.Code];
            Assert.Equal(englishKeys, catalog.Keys.OrderBy(key => key).ToList());
            Assert.All(catalog, pair => Assert.False(string.IsNullOrWhiteSpace(pair.Value)));
        }
    }

    [Fact]
    public void LanguageOptions_ContainAllRequestedLanguages()
    {
        var codes = LocalizationService.Instance.Languages.Select(language => language.Code).ToList();
        Assert.Equal(["en", "id", "zh", "uk", "th", "vi", "ja"], codes);
    }

    private static Dictionary<string, Dictionary<string, string>> LoadCatalogs()
    {
        var assembly = typeof(LocalizationService).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Localization.", StringComparison.Ordinal) &&
                           name.EndsWith(".json", StringComparison.Ordinal))
            .ToList();

        var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var resource in resources)
        {
            var withoutExtension = resource[..^5];
            var code = withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..];
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
            catalogs[code] = catalog ?? new Dictionary<string, string>();
        }

        return catalogs;
    }
}
