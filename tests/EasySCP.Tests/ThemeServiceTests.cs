using Avalonia.Styling;
using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class ThemeServiceTests
{
    [Theory]
    [InlineData(null, ThemeService.System)]
    [InlineData("", ThemeService.System)]
    [InlineData("system", ThemeService.System)]
    [InlineData("light", ThemeService.Light)]
    [InlineData("DARK", ThemeService.Dark)]
    [InlineData(" hacker ", ThemeService.Hacker)]
    [InlineData("midnight", ThemeService.System)]
    public void Normalize_ReturnsSupportedThemeOrSystem(string? input, string expected)
    {
        Assert.Equal(expected, ThemeService.Normalize(input));
    }

    [Fact]
    public void HackerVariant_InheritsDarkResources()
    {
        Assert.Equal("Hacker", ThemeService.HackerVariant.Key);
        Assert.Equal(ThemeVariant.Dark, ThemeService.HackerVariant.InheritVariant);
    }

    [Fact]
    public void ToVariant_MapsHackerToCustomVariant()
    {
        Assert.Same(ThemeService.HackerVariant, ThemeService.ToVariant(ThemeService.Hacker));
        Assert.Equal(ThemeVariant.Default, ThemeService.ToVariant(ThemeService.System));
        Assert.Equal(ThemeVariant.Light, ThemeService.ToVariant(ThemeService.Light));
        Assert.Equal(ThemeVariant.Dark, ThemeService.ToVariant(ThemeService.Dark));
    }

    [Fact]
    public void FromVariant_MapsHackerVariantBackToSetting()
    {
        Assert.Equal(ThemeService.Hacker, ThemeService.FromVariant(ThemeService.HackerVariant));
        Assert.Equal(ThemeService.Light, ThemeService.FromVariant(ThemeVariant.Light));
        Assert.Equal(ThemeService.Dark, ThemeService.FromVariant(ThemeVariant.Dark));
    }
}
