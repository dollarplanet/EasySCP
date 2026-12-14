using Avalonia;
using Avalonia.Styling;

namespace EasySCP.Services;

/// <summary>
/// Maps the persisted theme preference ("system", "light", "dark" or "hacker")
/// to Avalonia's <see cref="ThemeVariant"/> and applies it application-wide.
/// </summary>
public static class ThemeService
{
    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";
    public const string Hacker = "hacker";

    /// <summary>
    /// Green terminal-inspired variant. It inherits from Dark so any Fluent2
    /// resource that is not overridden still resolves to a dark value.
    /// </summary>
    public static readonly ThemeVariant HackerVariant =
        new("Hacker", ThemeVariant.Dark);

    public static string Normalize(string? theme) =>
        theme?.Trim().ToLowerInvariant() switch
        {
            Light => Light,
            Dark => Dark,
            Hacker => Hacker,
            _ => System
        };

    public static ThemeVariant ToVariant(string? theme) =>
        Normalize(theme) switch
        {
            Light => ThemeVariant.Light,
            Dark => ThemeVariant.Dark,
            Hacker => HackerVariant,
            _ => ThemeVariant.Default
        };

    public static string FromVariant(ThemeVariant variant)
    {
        if (variant == ThemeVariant.Dark)
        {
            return Dark;
        }

        if (variant.Key is string key &&
            string.Equals(key, "Hacker", StringComparison.OrdinalIgnoreCase))
        {
            return Hacker;
        }

        return Light;
    }

    public static void Apply(string? theme)
    {
        if (Application.Current is { } application)
        {
            application.RequestedThemeVariant = ToVariant(theme);
        }
    }
}
