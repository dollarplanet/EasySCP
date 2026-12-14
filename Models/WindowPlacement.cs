namespace EasySCP.Models;

/// <summary>
/// Persisted placement of the main window. X/Y and Width/Height always describe
/// the window while it is in the normal (neither maximized nor fullscreen) state.
/// </summary>
public sealed class WindowPlacement
{
    public const string StateNormal = "normal";
    public const string StateMaximized = "maximized";
    public const string StateFullscreen = "fullscreen";

    public double Width { get; set; } = 1240;

    public double Height { get; set; } = 820;

    public int? X { get; set; }

    public int? Y { get; set; }

    public string State { get; set; } = StateNormal;
}
