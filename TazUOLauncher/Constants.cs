namespace TazUOLauncher;

internal static class CONSTANTS {
    public const string PLAY_BUTTON_PLAY = "Play";
    public const string PLAY_BUTTON_UPDATE_LAUNCHER = "Update Launcher";
    public const string PLAY_BUTTON_UPDATING_LAUNCHER = "Updating Launcher...";
    public const string PLAY_BUTTON_RESTART_LAUNCHER = "Restart Launcher";
    public const string LAUNCHER_UPDATE_READY_NOTICE = "The launcher update is ready. Restart the launcher to finish.";
    public const string DEV_CHANNEL_RELEASE_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-client/releases/latest";
    public const string MAIN_CHANNEL_RELEASE_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-client/releases/latest";
    public const string LAUNCHER_RELEASE_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-launcher/releases/latest";
    // A small file TUO-Deploy publishes beside each client release, holding just its version. Release files
    // aren't counted against GitHub's API limit, so the launcher can check this every minute and only asks the
    // API (60 requests an hour per connection) when the version actually changes.
    public const string CLIENT_VERSION_FILE_URL = "https://github.com/paradiseuo/paradiseuo-client/releases/latest/download/version.txt";
    public const string LAUNCHER_LATEST_URL = "https://github.com/paradiseuo/paradiseuo-launcher/releases/latest";
    public const string NET472_CHANNEL_RELEASE_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-client/releases/latest";
    public const string WIKI_URL = "https://paradiseuo.com";
    public const string PATCH_NOTES_URL = WIKI_URL + "/patch_notes";
    public const string PATCH_NOTES_SOURCE_URL = WIKI_URL + "/s/en/patch_notes";
    // Selectable server presets. A missing file just leaves the preset list empty.
    public const string SERVER_PRESETS_URL = "https://raw.githubusercontent.com/paradiseuo/paradiseuo-launcher/main/servers.json";
    public const string REMOTE_VERSION_FORMAT = "Remote Version: {0}";
    public const string LOCAL_VERSION_FORMAT = "Local Version: {0}";
    public const string CLIENT_DIRECTORY_NAME = "ParadiseUO";
    public const string CLIENT_UPDATE_AVAILABLE = "Client update available";
    public const string NO_CLIENT_AVAILABLE = "Client not installed";
    public const string EDIT_PROFILES = "[ Edit Profiles ]";
    public const string ZIP_STARTS_WITH = "ParadiseUO";
    public const string CLASSIC_EXE_NAME = "ClassicUO";
    public const string NATIVE_EXECUTABLE_NAME = "ParadiseUO";
    public const string PROCESS_NAME = "ParadiseUO";

    // PR test builds: the TUO-PR-Build action publishes a GitHub release for a PR (named after the PR title)
    // with the same per-platform zips that normal releases provide, tagged "pr-<number>-test-build". These
    // let players test features in open PRs before they are merged. Release assets have public download URLs,
    // so no token is needed. {0} is the PR number.
    public const string PR_LIST_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-client/pulls?state=open&per_page=100";
    public const string RELEASES_URL = "https://api.github.com/repos/paradiseuo/paradiseuo-client/releases?per_page=100";
    public const string PR_BUILD_TAG_FORMAT = "pr-{0}-test-build";
}