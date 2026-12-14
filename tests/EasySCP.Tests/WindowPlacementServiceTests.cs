using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class WindowPlacementServiceTests
{
    private static readonly ScreenArea Primary =
        new(0, 0, 1920, 1040, 1.0, true);

    private static readonly ScreenArea Secondary =
        new(-1280, 0, 1280, 1000, 1.0, false);

    [Fact]
    public void Resolve_CentersOnPrimaryWhenSavedPositionIsOffScreen()
    {
        var saved = new WindowPlacement
        {
            Width = 1200,
            Height = 800,
            X = 5000,
            Y = 5000,
            State = WindowPlacement.StateNormal
        };

        var resolved = WindowPlacementService.Resolve(saved, [Primary, Secondary], 1000, 680);

        Assert.Equal(1200, resolved.Width);
        Assert.Equal(800, resolved.Height);
        Assert.Equal(360, resolved.X);
        Assert.Equal(120, resolved.Y);
        Assert.Equal(WindowPlacement.StateNormal, resolved.State);
    }

    [Fact]
    public void Resolve_KeepsPositionOnSecondaryScreenWithNegativeCoordinates()
    {
        var saved = new WindowPlacement
        {
            Width = 1000,
            Height = 700,
            X = -1200,
            Y = 50,
            State = WindowPlacement.StateMaximized
        };

        var resolved = WindowPlacementService.Resolve(saved, [Primary, Secondary], 1000, 680);

        Assert.Equal(1000, resolved.Width);
        Assert.Equal(700, resolved.Height);
        Assert.Equal(-1200, resolved.X);
        Assert.Equal(50, resolved.Y);
        Assert.Equal(WindowPlacement.StateMaximized, resolved.State);
    }

    [Fact]
    public void Resolve_ClampsOversizedWindowIntoWorkingArea()
    {
        var saved = new WindowPlacement
        {
            Width = 4000,
            Height = 3000,
            X = 1900,
            Y = 1000,
            State = WindowPlacement.StateNormal
        };

        var resolved = WindowPlacementService.Resolve(saved, [Primary], 1000, 680);

        Assert.Equal(1920, resolved.Width);
        Assert.Equal(1040, resolved.Height);
        Assert.Equal(0, resolved.X);
        Assert.Equal(0, resolved.Y);
    }

    [Fact]
    public void Resolve_EnforcesMinimumSize()
    {
        var saved = new WindowPlacement
        {
            Width = 200,
            Height = 100,
            X = 100,
            Y = 100
        };

        var resolved = WindowPlacementService.Resolve(saved, [Primary], 1000, 680);

        Assert.Equal(1000, resolved.Width);
        Assert.Equal(680, resolved.Height);
        Assert.Equal(100, resolved.X);
        Assert.Equal(100, resolved.Y);
    }

    [Fact]
    public void Resolve_CentersOnPrimaryWhenNoScreensAreAvailable()
    {
        var saved = new WindowPlacement
        {
            Width = 200,
            Height = 100,
            X = 123,
            Y = 456,
            State = "maximized"
        };

        var resolved = WindowPlacementService.Resolve(saved, [], 1000, 680);

        Assert.Equal(1000, resolved.Width);
        Assert.Equal(680, resolved.Height);
        Assert.Equal(123, resolved.X);
        Assert.Equal(456, resolved.Y);
        Assert.Equal(WindowPlacement.StateMaximized, resolved.State);
    }

    [Theory]
    [InlineData("maximized", WindowPlacement.StateMaximized)]
    [InlineData(" FULLSCREEN ", WindowPlacement.StateFullscreen)]
    [InlineData("minimized", WindowPlacement.StateNormal)]
    [InlineData(null, WindowPlacement.StateNormal)]
    public void NormalizeState_ReturnsSupportedState(string? input, string expected)
    {
        Assert.Equal(expected, WindowPlacementService.NormalizeState(input));
    }
}
