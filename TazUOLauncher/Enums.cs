namespace TazUOLauncher;

public enum ReleaseChannel
{
    INVALID,
    MAIN,
    DEV,
    LAUNCHER,
    NET472
}

public enum ClientStatus
{
    INITIALIZING,
    DOWNLOAD_IN_PROGRESS,
    NO_LOCAL_CLIENT,
    READY
}

/// <summary>Progress of a pending launcher update. Anything but <see cref="None"/> takes over the Play button.</summary>
public enum LauncherUpdateState
{
    None,
    Available,
    Downloading,
    ReadyToRestart
}
