namespace EjafCamScreen.Core.Configuration;

public enum CloseBehavior
{
    Ask,
    MinimizeToTray,
    Exit,
}

public enum ThemeMode
{
    System,
    Light,
    Dark,
}

public enum QualityProfile
{
    Low,
    Medium,
    High,
    Ultra,
}

/// <summary>
/// Persisted, non-secret settings. Secrets (password hashes, stream credentials) never live here;
/// they belong to the Security project's protected storage (Phase 5).
/// </summary>
public sealed record AppConfig
{
    /// <summary>Bump this and add an <see cref="IConfigMigration"/> whenever the shape changes.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public VideoConfig Video { get; init; } = new();

    public RtspConfig Rtsp { get; init; } = new();

    public OnvifConfig Onvif { get; init; } = new();

    public LifecycleConfig Lifecycle { get; init; } = new();

    public UiConfig Ui { get; init; } = new();
}

public sealed record VideoConfig
{
    public QualityProfile Profile { get; init; } = QualityProfile.Medium;

    public int Fps { get; init; } = 30;

    /// <summary>Bounded frame queue depth between capture and encode.</summary>
    public int FrameQueueCapacity { get; init; } = 3;
}

public sealed record RtspConfig
{
    public int Port { get; init; } = 8554;

    public string Path { get; init; } = "screen";

    public string BindAddress { get; init; } = "0.0.0.0";
}

public sealed record OnvifConfig
{
    public bool Enabled { get; init; } = true;

    public int HttpPort { get; init; } = 8080;
}

public sealed record LifecycleConfig
{
    public bool StartWithWindows { get; init; }

    public bool WasStreamingAtShutdown { get; init; }
}

public sealed record UiConfig
{
    public CloseBehavior CloseBehavior { get; init; } = CloseBehavior.Ask;

    public ThemeMode Theme { get; init; } = ThemeMode.System;

    public string Language { get; init; } = "en";

    public int SettingsLockTimeoutMinutes { get; init; } = 5;
}
