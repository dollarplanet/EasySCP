using EasySCP.Models;

namespace EasySCP.Services;

public readonly record struct ScreenArea(
    int X,
    int Y,
    int Width,
    int Height,
    double Scaling,
    bool IsPrimary);

public readonly record struct ResolvedWindowPlacement(
    double Width,
    double Height,
    int? X,
    int? Y,
    string State);

/// <summary>
/// Normalizes persisted window placement and resolves it against the screens
/// that are currently available so a window never opens off-screen.
/// </summary>
public static class WindowPlacementService
{
    public const double DefaultWidth = 1240;
    public const double DefaultHeight = 820;

    public static string NormalizeState(string? state) =>
        state?.Trim().ToLowerInvariant() switch
        {
            WindowPlacement.StateMaximized => WindowPlacement.StateMaximized,
            WindowPlacement.StateFullscreen => WindowPlacement.StateFullscreen,
            _ => WindowPlacement.StateNormal
        };

    public static WindowPlacement Normalize(WindowPlacement? placement)
    {
        var width = placement?.Width ?? DefaultWidth;
        var height = placement?.Height ?? DefaultHeight;
        if (!double.IsFinite(width) || width <= 0)
        {
            width = DefaultWidth;
        }

        if (!double.IsFinite(height) || height <= 0)
        {
            height = DefaultHeight;
        }

        return new WindowPlacement
        {
            Width = width,
            Height = height,
            X = placement?.X,
            Y = placement?.Y,
            State = NormalizeState(placement?.State)
        };
    }

    public static ResolvedWindowPlacement Resolve(
        WindowPlacement? saved,
        IReadOnlyList<ScreenArea> screens,
        double minWidth,
        double minHeight)
    {
        var placement = Normalize(saved);
        var minimumWidth = double.IsFinite(minWidth) && minWidth > 0 ? minWidth : 0;
        var minimumHeight = double.IsFinite(minHeight) && minHeight > 0 ? minHeight : 0;

        if (screens is null || screens.Count == 0)
        {
            return new ResolvedWindowPlacement(
                Math.Max(minimumWidth, placement.Width),
                Math.Max(minimumHeight, placement.Height),
                placement.X,
                placement.Y,
                placement.State);
        }

        ScreenArea? matching = null;
        if (placement.X is int savedX && placement.Y is int savedY)
        {
            foreach (var screen in screens)
            {
                if (screen.Width <= 0 || screen.Height <= 0)
                {
                    continue;
                }

                if (savedX >= screen.X &&
                    savedX < screen.X + screen.Width &&
                    savedY >= screen.Y &&
                    savedY < screen.Y + screen.Height)
                {
                    matching = screen;
                    break;
                }
            }
        }

        var target = matching ?? FindPrimaryOrFirst(screens);
        var scaling = target.Scaling > 0 && double.IsFinite(target.Scaling) ? target.Scaling : 1.0;
        var screenWidth = Math.Max(0, target.Width / scaling);
        var screenHeight = Math.Max(0, target.Height / scaling);

        var width = Math.Clamp(placement.Width, minimumWidth, Math.Max(minimumWidth, screenWidth));
        var height = Math.Clamp(placement.Height, minimumHeight, Math.Max(minimumHeight, screenHeight));
        var pixelWidth = (int)Math.Round(width * scaling);
        var pixelHeight = (int)Math.Round(height * scaling);

        int x;
        int y;
        if (matching is not null)
        {
            x = Math.Clamp(placement.X!.Value, target.X, Math.Max(target.X, target.X + target.Width - pixelWidth));
            y = Math.Clamp(placement.Y!.Value, target.Y, Math.Max(target.Y, target.Y + target.Height - pixelHeight));
        }
        else
        {
            // No usable saved position (first run, monitor removed, or position
            // unavailable): center the window on the primary screen.
            x = target.X + Math.Max(0, (target.Width - pixelWidth) / 2);
            y = target.Y + Math.Max(0, (target.Height - pixelHeight) / 2);
        }

        return new ResolvedWindowPlacement(width, height, x, y, placement.State);
    }

    private static ScreenArea FindPrimaryOrFirst(IReadOnlyList<ScreenArea> screens)
    {
        foreach (var screen in screens)
        {
            if (screen.IsPrimary)
            {
                return screen;
            }
        }

        return screens[0];
    }
}
