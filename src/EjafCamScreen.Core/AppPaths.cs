namespace EjafCamScreen.Core;

/// <summary>Per-user data locations: %LOCALAPPDATA%\EjafCamScreen on Windows.</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EjafCamScreen");
    }

    public string Root { get; }

    public string ConfigFile => Path.Combine(Root, "config.json");

    public string LogDirectory => Path.Combine(Root, "logs");
}
