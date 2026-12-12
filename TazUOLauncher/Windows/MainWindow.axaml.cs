using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Timers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace TazUOLauncher;

public partial class MainWindow : Window
{
    public static Window Instance { get; private set; }
    private MainWindowViewModel viewModel;
    private ClientStatus clientStatus = ClientStatus.INITIALIZING;
    private ReleaseChannel nextDownloadType = ReleaseChannel.INVALID;
    private bool checksInProgress;
    // The published version that last sent the quick check to the GitHub API, so each new version costs one query.
    private Version? lastQueriedPublishedVersion;
    private ProfileEditorWindow? profileWindow;
    private Profile? selectedProfile;
    private RelayCommand? refreshPRBuildsCommand;
    private IImage? defaultBackground;
    public MainWindow()
    {
        Instance = this;
        InitializeComponent();

        defaultBackground = BackgroundImage.Source;

        DataContext = viewModel = new MainWindowViewModel();

        // Only the main channel is offered, so older settings pointing elsewhere are reset.
        LauncherSettings.GetLauncherSaveFile.DownloadChannel = ReleaseChannel.MAIN;
        viewModel.MainChannelSelected = true;
        viewModel.DevChannelSelected = false;
        viewModel.LegacyChannelSelected = false;

        // Warm the server preset cache so presets are ready as soon as the profile editor opens.
        _ = ServerPresetManager.GetPresetsAsync();

        _ = DoChecksAsync();
        LoadProfiles();

        Timer periodicChecks = new Timer(TimeSpan.FromHours(1));
        periodicChecks.AutoReset = false;
        periodicChecks.Elapsed += async (sender, args) => 
        {
            try
            {
                await Dispatcher.UIThread.InvokeAsync(DoChecksAsync);
            }
            finally
            {
                periodicChecks.Start();
            }
        };
        periodicChecks.Start();

        // Picks up a new client within about a minute, and installs one that waited for the game to close.
        Timer quickChecks = new Timer(TimeSpan.FromMinutes(1));
        quickChecks.AutoReset = false;
        quickChecks.Elapsed += async (sender, args) =>
        {
            try
            {
                await Dispatcher.UIThread.InvokeAsync(QuickUpdateCheckAsync);
            }
            finally
            {
                quickChecks.Start();
            }
        };
        quickChecks.Start();
    }
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        profileWindow?.Close();

        _ = LauncherSettings.GetLauncherSaveFile.Save();

        base.OnClosing(e);
    }

    private async Task LoadNews()
    {
        string news = BuildInfo.IsDebug
            ? "# Patch Notes\n\n## 2026.01.01\n- A short line\n- A much longer line that runs on and on so that it has to wrap at least once inside the patch notes panel, to check the wrapping\n  - A nested line under it\n- A line with *emphasis* and **strong** text\n\nOlder patch notes are on the [wiki](https://paradiseuo.com/patch_notes)."
            : await PatchNotes.GetMarkdownAsync();

        Dispatcher.UIThread.Post(() => ShowNews(news));
    }

    private static readonly System.Text.RegularExpressions.Regex NewsLink = new(@"\[(?<text>[^\]]*)\]\((?<url>[^)]*)\)");
    private static readonly System.Text.RegularExpressions.Regex NewsEmphasis = new(@"\*{1,2}(?<text>[^*\n]+?)\*{1,2}");

    /// <summary>
    /// Fills the news panel from the patch notes' markdown, one wrapping text block per heading, bullet, or line.
    /// Native text is measured and drawn with the same font, so no line can run past the panel's edge.
    /// </summary>
    private void ShowNews(string markdown)
    {
        NewsPanel.Children.Clear();

        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();

            if (line.Length == 0)
                continue;

            int indent = line.Length - line.TrimStart().Length;
            string text = line.Trim();

            if (text.StartsWith("### "))
                NewsPanel.Children.Add(NewsText(text[4..], 14, "#AB7100", FontWeight.Bold, new Thickness(0, 8, 0, 0)));
            else if (text.StartsWith("## "))
                NewsPanel.Children.Add(NewsText(text[3..], 16, "#3498db", FontWeight.Bold, new Thickness(0, 12, 0, 2)));
            else if (text.StartsWith("# "))
                NewsPanel.Children.Add(NewsText(text[2..], 20, "#3498db", FontWeight.Bold, new Thickness(0, 0, 0, 4)));
            else if (text.StartsWith("- ") || text.StartsWith("* "))
                NewsPanel.Children.Add(NewsBullet(text[2..], indent / 2));
            else
                NewsPanel.Children.Add(NewsText(text, 13, "#FFFFFF", FontWeight.Normal, new Thickness(0, 4, 0, 0)));
        }

        // Room at the bottom so the last line clears the panel's edge when scrolled all the way down.
        NewsPanel.Children.Add(new Border { Height = 24 });
    }

    private static string NewsPlain(string text)
    {
        string unlinked = NewsLink.Replace(text, "${text} (${url})");
        return NewsEmphasis.Replace(unlinked, "${text}");
    }

    private static TextBlock NewsText(string text, double size, string color, FontWeight weight, Thickness margin)
    {
        return new TextBlock
        {
            Text = NewsPlain(text),
            TextWrapping = TextWrapping.Wrap,
            FontSize = size,
            FontWeight = weight,
            Foreground = Brush.Parse(color),
            Margin = margin
        };
    }

    private static Control NewsBullet(string text, int level)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(8 + 16 * level, 0, 0, 0)
        };

        var dot = new TextBlock { Text = "\u2022", FontSize = 13, Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0) };
        TextBlock body = NewsText(text, 13, "#FFFFFF", FontWeight.Normal, new Thickness(0));

        Grid.SetColumn(dot, 0);
        Grid.SetColumn(body, 1);
        grid.Children.Add(dot);
        grid.Children.Add(body);

        return grid;
    }

    private async void LoadProfiles()
    {
        await ProfileManager.GetAllProfiles();
        SetProfileSelectorComboBox();
    }
    private async Task DoChecksAsync()
    {
        checksInProgress = true;
        try
        {
            await RunChecksAsync();
        }
        finally
        {
            checksInProgress = false;
        }
    }
    private async Task RunChecksAsync()
    {
        var newsTask = LoadNews();
        var remoteVersionInfo = UpdateHelper.GetAllReleaseData(LauncherSettings.GetLauncherSaveFile.DownloadChannel);
        ClientExistsChecks(); //Doesn't need to wait for release data

        await remoteVersionInfo; //Things after this are waiting for release data
        UpdateVersionStrings();
        CheckLauncherVersion();
        ClientUpdateChecks();
        try
        {
            await newsTask;
        }
        catch
        {
        }

        // A launcher update restarts the launcher, so a client download now would only be cut off.
        bool clientAutoUpdated = viewModel.LauncherUpdateState == LauncherUpdateState.None && await AutoUpdateHandler();
        if (!clientAutoUpdated)
            HandleUpdates();
    }
    private void SetProfileSelectorComboBox()
    {
        var items = new ObservableCollection<ProfileSelectorItem>
        {
            new ProfileSelectorItem { Name = CONSTANTS.EDIT_PROFILES, IsEditProfiles = true }
        };

        foreach (var name in ProfileManager.GetProfileNames())
        {
            items.Add(new ProfileSelectorItem { Name = name });
        }

        viewModel.Profiles = items;

        int i = 0;
        foreach (var item in items)
        {
            if (item.Name == LauncherSettings.GetLauncherSaveFile.LastSelectedProfileName)
            {
                ProfileSelector.SelectedIndex = i;
                break;
            }
            i++;
        }

        _ = LoadProfileIconsAsync(items);
    }

    /// <summary>Loads each profile's dropdown icon from the public preset matching its server address and port.</summary>
    private async Task LoadProfileIconsAsync(IEnumerable<ProfileSelectorItem> items)
    {
        var presets = await ServerPresetManager.GetPresetsAsync();

        foreach (var item in items)
        {
            if (item.IsEditProfiles) continue;

            var profile = ProfileManager.AllProfiles.FirstOrDefault(p => p.Name == item.Name);
            if (profile == null) continue;

            var preset = ServerPresetManager.FindByServer(presets, profile.CUOSettings.IP, profile.CUOSettings.Port);
            if (preset == null || string.IsNullOrWhiteSpace(preset.Icon)) continue;

            var bitmap = await RemoteImageLoader.LoadAsync(preset.Icon);
            if (bitmap != null)
                await Dispatcher.UIThread.InvokeAsync(() => item.Icon = bitmap);
        }
    }
    private void CheckLauncherVersion()
    {
        if (!UpdateHelper.HaveData(ReleaseChannel.LAUNCHER)) return;

        var data = UpdateHelper.ReleaseData[ReleaseChannel.LAUNCHER];
        if (data.GetVersion() <= LauncherVersion.GetLauncherVersion())
            return;

        viewModel.DangerNoticeString = $"A launcher update is available! ({LauncherVersion.GetLauncherVersion().ToHumanReable()} -> {data.GetVersion().ToHumanReable()})";

        // Without an updater, or inside a protected app bundle, the update can only be done by hand.
        if (!CanSelfUpdate())
        {
            viewModel.ShowLauncherUpdateButton = true;
            return;
        }

        viewModel.LauncherUpdateState = LauncherUpdateState.Available;
        if (LauncherSettings.GetLauncherSaveFile.AutoDownloadUpdates)
            _ = DownloadLauncherUpdateAsync();
    }
    private void UpdateVersionStrings()
    {
        if (UpdateHelper.HaveData(LauncherSettings.GetLauncherSaveFile.DownloadChannel))
            viewModel.RemoteVersionString = string.Format(CONSTANTS.REMOTE_VERSION_FORMAT, UpdateHelper.ReleaseData[LauncherSettings.GetLauncherSaveFile.DownloadChannel].GetVersion().ToHumanReable());
    }
    private void ClientExistsChecks()
    {
        if (!ClientHelper.ExecutableExists())
        {
            viewModel.LocalVersionString = string.Format(CONSTANTS.LOCAL_VERSION_FORMAT, "N/A");
            clientStatus = ClientStatus.NO_LOCAL_CLIENT;
            nextDownloadType = LauncherSettings.GetLauncherSaveFile.DownloadChannel;
        }
        else
        {
            viewModel.DangerNoticeString = string.Empty;
            viewModel.LocalVersionString = string.Format(CONSTANTS.LOCAL_VERSION_FORMAT, ClientHelper.LocalClientVersion.ToHumanReable());
            viewModel.PlayButtonEnabled = true;
            clientStatus = ClientStatus.READY;
        }
    }
    private void ClientUpdateChecks()
    {
        if (clientStatus > ClientStatus.NO_LOCAL_CLIENT) //Only check for updates if we have a client installed already
            if (UpdateHelper.HaveData(LauncherSettings.GetLauncherSaveFile.DownloadChannel))
            {
                if (UpdateHelper.ReleaseData[LauncherSettings.GetLauncherSaveFile.DownloadChannel].GetVersion() > ClientHelper.LocalClientVersion)
                {
                    nextDownloadType = LauncherSettings.GetLauncherSaveFile.DownloadChannel;
                }
            }
    }
    private void HandleUpdates()
    {
        if (nextDownloadType != ReleaseChannel.INVALID)
        {
            switch (nextDownloadType)
            {
                case ReleaseChannel.MAIN or ReleaseChannel.DEV or ReleaseChannel.NET472:
                    viewModel.UpdateButtonString = clientStatus == ClientStatus.NO_LOCAL_CLIENT ? CONSTANTS.NO_CLIENT_AVAILABLE : CONSTANTS.CLIENT_UPDATE_AVAILABLE;
                    viewModel.ShowDownloadAvailableButton = true;
                    break;
            }
        }
    }

    /// <summary>
    /// Runs every minute: asks GitHub for full release data only when the published version file shows a client
    /// newer than the one already known, and otherwise installs an update that was held back while a client ran.
    /// </summary>
    /// <remarks>
    /// "A client ran" means any ParadiseUO process, so with several clients open the update waits for the last one.
    /// </remarks>
    private async Task QuickUpdateCheckAsync()
    {
        if (checksInProgress || clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS || viewModel.LauncherUpdateState != LauncherUpdateState.None)
            return;

        Version? published = await UpdateHelper.TryGetPublishedClientVersion();
        ReleaseChannel channel = LauncherSettings.GetLauncherSaveFile.DownloadChannel;
        Version known = UpdateHelper.HaveData(channel) ? UpdateHelper.ReleaseData[channel].GetVersion() : new Version(0, 0, 0);

        if (published != null && published > known && published != lastQueriedPublishedVersion)
        {
            lastQueriedPublishedVersion = published;
            await DoChecksAsync();
            return;
        }

        if (nextDownloadType != ReleaseChannel.INVALID && nextDownloadType != ReleaseChannel.LAUNCHER)
            await AutoUpdateHandler();
    }

    /// <summary>
    /// Must be called after ClientUpdateChecks
    /// </summary>
    private async Task<bool> AutoUpdateHandler()
    {
        if (nextDownloadType == ReleaseChannel.INVALID) return false;

        if (clientStatus <= ClientStatus.DOWNLOAD_IN_PROGRESS) return false;
        
        // Never interrupt someone who is playing: while any client runs, the update waits behind the download
        // button, and the minute check installs it once the last client has closed.
        if (UpdateHelper.IsClientRunning()) return false;

        if (nextDownloadType > ReleaseChannel.INVALID && LauncherSettings.GetLauncherSaveFile.AutoDownloadUpdates)
        {
            await DoNextDownload();
            return true;
        }

        return false;
    }
    private async Task DoNextDownload()
    {
        if (nextDownloadType == ReleaseChannel.INVALID || clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS) return;

        if (nextDownloadType != ReleaseChannel.LAUNCHER && !await UpdateHelper.ProcessRunningShouldWeProceed(this))
        {
            return;
        }

        viewModel.ShowDownloadAvailableButton = false;
        var prog = new DownloadProgress();
        prog.DownloadProgressChanged += (_, _) =>
        {
            Dispatcher.UIThread.InvokeAsync(() => viewModel.DownloadProgressBarPercent = (int)(prog.ProgressPercentage * 100));
        };

        viewModel.PlayButtonEnabled = false;
        clientStatus = ClientStatus.DOWNLOAD_IN_PROGRESS;
        viewModel.ShowDownloadAvailableButton = false;
        viewModel.DownloadProgressBarPercent = 0;
        viewModel.ShowDownloadProgressBar = true;

        UpdateHelper.DownloadAndInstallZip(nextDownloadType, prog, () =>
        {
            viewModel.ShowDownloadProgressBar = false;
            nextDownloadType = ReleaseChannel.INVALID;
            ClientHelper.LocalClientVersion = ClientHelper.LocalClientVersion; //Client version is re-checked when setting this var
            ClientExistsChecks();
            ClientUpdateChecks();
            HandleUpdates();
        });
    }
    private void OpenEditProfiles()
    {
        if (profileWindow != null)
        {
            profileWindow.Show();
            return;
        }
        profileWindow = new ProfileEditorWindow();
        profileWindow.Show();
        profileWindow.Closed += (s, e) =>
        {
            profileWindow = null;
            LoadProfiles();
        };
    }

    public void SetStableChannelClicked(object sender, RoutedEventArgs args)
    {
        if (LauncherSettings.GetLauncherSaveFile.DownloadChannel == ReleaseChannel.MAIN) return;
        
        _ = Utility.ShowConfirmationDialog(this, 
            "Are you sure?", 
            "Changing channels will remove the current installation to ensure we have the correct files.\n" +
            "This is safe, your settings and profile data are saved, but if you store other files in the same ParadiseUO folder, they will be removed.",
            b =>
            {
                if (!b) return;
                
                Dispatcher.UIThread.Invoke(() =>
                {
                    viewModel.MainChannelSelected = true;
                    viewModel.DevChannelSelected = false;
                    viewModel.LegacyChannelSelected = false;
                    LauncherSettings.GetLauncherSaveFile.DownloadChannel = ReleaseChannel.MAIN;

                    RecheckAfterChannelUpdated();
                });
            });
    }
    public void SetDevChannelClicked(object sender, RoutedEventArgs args)
    {
        if (LauncherSettings.GetLauncherSaveFile.DownloadChannel == ReleaseChannel.DEV) return;
        
        _ = Utility.ShowConfirmationDialog(this, 
            "Are you sure?", 
            "Changing channels will remove the current installation to ensure we have the correct files.\n" +
            "This is safe, your settings and profile data are saved, but if you store other files in the same ParadiseUO folder, they will be removed.",
            b =>
            {
                if (!b) return;
                
                Dispatcher.UIThread.Invoke(() =>
                {
                    viewModel.DevChannelSelected = true;
                    viewModel.MainChannelSelected = false;
                    viewModel.LegacyChannelSelected = false;
                    LauncherSettings.GetLauncherSaveFile.DownloadChannel = ReleaseChannel.DEV;
                    RecheckAfterChannelUpdated();
                });
            });
    }
    public void SetLegacyChannelClicked(object sender, RoutedEventArgs args)
    {
        if (LauncherSettings.GetLauncherSaveFile.DownloadChannel == ReleaseChannel.NET472) return;
        
        _ = Utility.ShowConfirmationDialog(this, 
            "Are you sure?", 
            "Changing channels will remove the current installation to ensure we have the correct files.\n" +
            "This is safe, your settings and profile data are saved, but if you store other files in the same ParadiseUO folder, they will be removed.",
            b =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    if (!b) return;
                    
                    viewModel.DevChannelSelected = false;
                    viewModel.MainChannelSelected = false;
                    viewModel.LegacyChannelSelected = true;
                    LauncherSettings.GetLauncherSaveFile.DownloadChannel = ReleaseChannel.NET472;
                    RecheckAfterChannelUpdated();
                });
            });
    }

    private async void RecheckAfterChannelUpdated()
    {
        var releaseData= UpdateHelper.GetAllReleaseData(LauncherSettings.GetLauncherSaveFile.DownloadChannel);
        viewModel.RemoteVersionString = string.Format(CONSTANTS.REMOTE_VERSION_FORMAT, "Checking");
        _ = LoadNews();
        ClientHelper.CleanUpClientFiles(); //Clean up files before redownloading to avoid errors
        
        ClientHelper.LocalClientVersion = ClientHelper.LocalClientVersion; //Client version is re-checked when setting this var
        ClientExistsChecks();

        await releaseData;
        
        UpdateVersionStrings();
        ClientUpdateChecks();
        if(!await AutoUpdateHandler())
            HandleUpdates();
    }
    public void PlayButtonClicked(object sender, RoutedEventArgs args)
    {
        switch (viewModel.LauncherUpdateState)
        {
            case LauncherUpdateState.Available:
                _ = DownloadLauncherUpdateAsync();
                return;
            case LauncherUpdateState.ReadyToRestart:
                RestartIntoLauncherUpdate();
                return;
            case LauncherUpdateState.Downloading:
                return;
        }

        ClientHelper.TrySetPlusXUnix();
        if (selectedProfile != null)
            Utility.LaunchClient(selectedProfile, this);
    }
    public void DownloadButtonClicked(object sender, RoutedEventArgs args)
    {
        _ = DoNextDownload();
    }
    public void ProfileSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        var dd = ((ComboBox)sender);
        if (dd == null) return;

        if (dd.SelectedItem is not ProfileSelectorItem item) return;

        if (item.IsEditProfiles)
        { //Edit Profile
            OpenEditProfiles();
            dd.SelectedIndex = -1;
        }
        else if (ProfileManager.TryFindProfile(item.Name, out selectedProfile) && selectedProfile != null)
        {
            LauncherSettings.GetLauncherSaveFile.LastSelectedProfileName = selectedProfile.Name;
            UpdateServerInfo(selectedProfile);
        }
    }
    /// <summary>
    /// Updates the bottom-left server icon/website and background for the selected profile, using the
    /// public preset that matches the profile's server address and port. Hidden when no preset matches
    /// or the matching preset has none set.
    /// </summary>
    private async void UpdateServerInfo(Profile profile)
    {
        var preset = await ServerPresetManager.FindByServerAsync(profile.CUOSettings.IP, profile.CUOSettings.Port);

        // Ignore the result if the user changed profiles while the presets were loading.
        if (selectedProfile != profile) return;

        string website = preset?.Website ?? string.Empty;
        string iconUrl = preset?.Icon ?? string.Empty;
        string backgroundUrl = preset?.Background ?? string.Empty;

        viewModel.ServerWebsite = website;
        viewModel.ServerHasWebsite = !string.IsNullOrWhiteSpace(website);
        viewModel.ServerHasIcon = !string.IsNullOrWhiteSpace(iconUrl);
        viewModel.ServerIconBitmap = null;
        viewModel.ShowServerInfo = viewModel.ServerHasWebsite || viewModel.ServerHasIcon;

        _ = UpdateBackgroundAsync(profile, backgroundUrl);

        if (!viewModel.ServerHasIcon) return;

        var bitmap = await RemoteImageLoader.LoadAsync(iconUrl);
        // Ignore the result if the user changed profiles while the icon was loading.
        if (bitmap != null && selectedProfile == profile)
            viewModel.ServerIconBitmap = bitmap;
    }

    /// <summary>Applies the custom background image, falling back to the default when unset.</summary>
    private async Task UpdateBackgroundAsync(Profile profile, string backgroundUrl)
    {
        if (string.IsNullOrWhiteSpace(backgroundUrl))
        {
            BackgroundImage.Source = defaultBackground;
            return;
        }

        var bitmap = await RemoteImageLoader.LoadAsync(backgroundUrl);
        // Ignore the result if the user changed profiles while the image was loading.
        if (selectedProfile == profile)
            BackgroundImage.Source = bitmap ?? defaultBackground;
    }

    public void OpenServerWebsiteClicked(object sender, RoutedEventArgs args)
    {
        if (!string.IsNullOrWhiteSpace(viewModel.ServerWebsite))
            WebLinks.OpenURLInBrowser(viewModel.ServerWebsite);
    }

    private static string UpdaterExeName => UPDATER_FILE_PREFIX + (PlatformHelper.IsWindows ? ".exe" : string.Empty);

    private const string UPDATER_FILE_PREFIX = "ParadiseUOUpdater";

    /// <summary>
    /// The folder holding the updater: update/ in current releases, or the launcher folder itself in installs made
    /// from older releases. <see langword="null"/> when neither has it.
    /// </summary>
    private static string? FindUpdaterFolder()
    {
        string[] candidates = [Path.Combine(PathHelper.LauncherPath, "update"), PathHelper.LauncherPath];
        foreach (string folder in candidates)
        {
            if (File.Exists(Path.Combine(folder, UpdaterExeName)))
                return folder;
        }

        return null;
    }

    /// <summary>Path of the downloaded launcher release, kept until the player restarts into it.</summary>
    private string? pendingLauncherZipPath;

    /// <summary>
    /// Whether the launcher can replace itself: the updater must be installed, and a macOS app bundle must be in a
    /// writable location.
    /// </summary>
    private static bool CanSelfUpdate()
    {
        if (FindUpdaterFolder() == null)
            return false;

        return !PathHelper.IsMacAppBundle || PathHelper.CanUpdateAppBundle();
    }

    /// <summary>Handles the notice bar's Download Launcher button, shown only when the launcher can't update itself.</summary>
    public async void GoToLauncherDownload(object sender, RoutedEventArgs args)
    {
        if (CanSelfUpdate())
        {
            await DownloadLauncherUpdateAsync();
            return;
        }

        if (PathHelper.IsMacAppBundle)
            viewModel.DangerNoticeString = "ParadiseUO Launcher is installed in a protected location. Download the update and replace the app manually.";

        WebLinks.OpenURLInBrowser(
            UpdateHelper.HaveData(ReleaseChannel.LAUNCHER)
                ? (UpdateHelper.ReleaseData[ReleaseChannel.LAUNCHER].html_url ?? CONSTANTS.LAUNCHER_LATEST_URL)
                : CONSTANTS.LAUNCHER_LATEST_URL);
    }

    /// <summary>
    /// Downloads the latest launcher release while the Play button shows progress, then turns it into Restart Launcher.
    /// On failure the Play button is handed back, so a broken update never locks the player out.
    /// </summary>
    private async Task DownloadLauncherUpdateAsync()
    {
        if (viewModel.LauncherUpdateState is LauncherUpdateState.Downloading or LauncherUpdateState.ReadyToRestart)
            return;

        viewModel.LauncherUpdateState = LauncherUpdateState.Downloading;
        viewModel.ShowLauncherUpdateButton = false;
        viewModel.ShowDownloadProgressBar = true;
        viewModel.DownloadProgressBarPercent = 0;

        var prog = new DownloadProgress();
        prog.DownloadProgressChanged += (_, _) =>
            Dispatcher.UIThread.InvokeAsync(() =>
                viewModel.DownloadProgressBarPercent = (int)(prog.ProgressPercentage * 100));

        string? zipPath = await UpdateHelper.DownloadLauncherZip(prog);
        viewModel.ShowDownloadProgressBar = false;

        if (zipPath == null)
        {
            viewModel.LauncherUpdateState = LauncherUpdateState.None;
            viewModel.ShowLauncherUpdateButton = true;
            viewModel.DangerNoticeString = PathHelper.IsMacAppBundle
                ? "Could not download the app update. Download the latest app bundle manually."
                : "Failed to download launcher update.";
            if (PathHelper.IsMacAppBundle)
                WebLinks.OpenURLInBrowser(CONSTANTS.LAUNCHER_LATEST_URL);
            return;
        }

        pendingLauncherZipPath = Path.GetFullPath(zipPath);
        viewModel.DangerNoticeString = CONSTANTS.LAUNCHER_UPDATE_READY_NOTICE;
        viewModel.LauncherUpdateState = LauncherUpdateState.ReadyToRestart;
    }

    /// <summary>Starts the updater on the downloaded release and closes the launcher; the updater reopens it.</summary>
    private void RestartIntoLauncherUpdate()
    {
        string? updaterFolder = FindUpdaterFolder();
        if (pendingLauncherZipPath == null || updaterFolder == null)
            return;

        // The updater runs from a temp copy so it can replace its own files in update/.
        var tPath = Directory.CreateTempSubdirectory();

        // Only the updater's own files: in older installs it shares the launcher folder.
        foreach (var updaterFile in Directory.EnumerateFiles(updaterFolder, UPDATER_FILE_PREFIX + "*"))
        {
            try
            {
                File.Copy(updaterFile, Path.Combine(tPath.FullName, Path.GetFileName(updaterFile)), true);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
            }
        }
        string updaterPath = Path.Combine(tPath.FullName, UpdaterExeName);

        MigrateOldUpdater();

        // Use absolute paths for all arguments so the updater operates on the correct locations
        // regardless of the working directory it inherits.
        string? rawExe = Process.GetCurrentProcess().MainModule?.FileName;
        string launcherTarget = PathHelper.AppBundlePath ?? (string.IsNullOrEmpty(rawExe) ? string.Empty : Path.GetFullPath(rawExe));
        // Trim any trailing directory separator: AppDomain.CurrentDomain.BaseDirectory always ends
        // with one, and a path like "C:\foo\bar\" inside quotes makes the \" look like an escaped
        // quote to Windows argument parsing, breaking the argument boundary.
        string updateDirectory = PathHelper.AppBundlePath == null
            ? PathHelper.LauncherPath
            : Directory.GetParent(PathHelper.AppBundlePath)!.FullName;
        string absoluteUpdateDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(updateDirectory));
        int pid = Environment.ProcessId;

        // On Windows, UseShellExecute=true (ShellExecuteEx) creates the updater outside the
        // launcher's Job Object so it survives the launcher exiting.
        // On macOS/Linux, UseShellExecute=true routes through open/xdg-open which cannot launch
        // raw binaries — use false to exec directly.
        Process.Start(new ProcessStartInfo(
            updaterPath,
            $"{pid} \"{pendingLauncherZipPath}\" \"{absoluteUpdateDirectory}\" \"{launcherTarget}\" \"{CONSTANTS.LAUNCHER_LATEST_URL}\"")
        {
            WorkingDirectory = tPath.FullName,
            UseShellExecute = PlatformHelper.IsWindows
        });

        ((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Shutdown();
    }

    /// <summary>
    /// The old update was stored directly in the launcher folder, for simplicity’s sake it is now store in update/
    /// </summary>
    private void MigrateOldUpdater()
    {
        try
        {
            foreach (var variable in Directory.EnumerateFiles(PathHelper.LauncherPath))
                if (Path.GetFileName(variable).StartsWith("ParadiseUOUpdater"))
                    File.Delete(variable);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
        }
    }
    
    public void EditProfilesClicked(object sender, RoutedEventArgs args)
    {
        OpenEditProfiles();
    }
    public void DownloadMainBuildClick(object sender, RoutedEventArgs args)
    {
        if (clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS) return;
        nextDownloadType = ReleaseChannel.MAIN;
        DoNextDownload();
    }
    public void DownloadDevBuildClick(object sender, RoutedEventArgs args)
    {
        if (clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS) return;
        nextDownloadType = ReleaseChannel.DEV;
        DoNextDownload();
    }
    public void DownloadLegacyBuildClick(object sender, RoutedEventArgs args)
    {
        if (clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS) return;
        nextDownloadType = ReleaseChannel.NET472;
        DoNextDownload();
    }

    private void InitPRBuildsMenu()
    {
        refreshPRBuildsCommand = new RelayCommand(() => _ = RefreshPRBuildsAsync());
        SetPRBuildsMenu(new[] { new PRBuildMenuItem { Header = "Loading PR builds..." } });
        _ = RefreshPRBuildsAsync();
    }

    /// <summary>Rebuilds the dynamic PR-builds menu, always keeping a Refresh action at the top.</summary>
    private void SetPRBuildsMenu(System.Collections.Generic.IEnumerable<PRBuildMenuItem> entries)
    {
        var items = new ObservableCollection<PRBuildMenuItem>
        {
            new PRBuildMenuItem { Header = "↻ Refresh", Command = refreshPRBuildsCommand }
        };

        foreach (var entry in entries)
            items.Add(entry);

        viewModel.PRBuilds = items;
    }

    private async Task RefreshPRBuildsAsync()
    {
        SetPRBuildsMenu(new[] { new PRBuildMenuItem { Header = "Loading PR builds..." } });

        var builds = await PRBuildHelper.GetPRBuildsAsync();

        var entries = new System.Collections.Generic.List<PRBuildMenuItem>();
        if (builds.Count == 0)
        {
            entries.Add(new PRBuildMenuItem { Header = "No PR builds available" });
        }
        else
        {
            foreach (var build in builds)
            {
                var captured = build;
                string header = captured.DisplayName;
                if (header.Length > 60)
                    header = header.Substring(0, 57) + "...";

                entries.Add(new PRBuildMenuItem
                {
                    Header = header,
                    Command = new RelayCommand(() => DownloadPRBuild(captured))
                });
            }
        }

        Dispatcher.UIThread.Post(() => SetPRBuildsMenu(entries));
    }

    private async void DownloadPRBuild(PRBuild build)
    {
        if (clientStatus == ClientStatus.DOWNLOAD_IN_PROGRESS) return;

        bool proceed = await Utility.ShowConfirmationDialog(this,
            "Install PR test build?",
            $"This will replace your current ParadiseUO installation with the build from:\n\n{build.DisplayName}\n\n" +
            "PR builds are unmerged and experimental, so they may be unstable. Your settings and profile data are kept.\n\n" +
            "Do you want to continue?");

        if (!proceed) return;

        if (!await UpdateHelper.ProcessRunningShouldWeProceed(this)) return;

        var prog = new DownloadProgress();
        prog.DownloadProgressChanged += (_, _) =>
            Dispatcher.UIThread.InvokeAsync(() => viewModel.DownloadProgressBarPercent = (int)(prog.ProgressPercentage * 100));

        viewModel.PlayButtonEnabled = false;
        viewModel.ShowDownloadAvailableButton = false;
        clientStatus = ClientStatus.DOWNLOAD_IN_PROGRESS;
        viewModel.DownloadProgressBarPercent = 0;
        viewModel.ShowDownloadProgressBar = true;

        bool ok = await PRBuildHelper.DownloadAndInstallPRBuildAsync(build, prog);

        viewModel.ShowDownloadProgressBar = false;

        ClientHelper.LocalClientVersion = ClientHelper.LocalClientVersion; //Client version is re-checked when setting this var
        ClientExistsChecks();

        if (ok)
        {
            // A freshly installed PR build shouldn't immediately be flagged for a channel re-download.
            nextDownloadType = ReleaseChannel.INVALID;
            viewModel.ShowDownloadAvailableButton = false;
        }
        else
        {
            viewModel.DangerNoticeString = "Failed to download the PR build. The artifact may have expired.";
            // Restore the normal update prompt (ClientExistsChecks may have queued a channel download).
            HandleUpdates();
        }
    }
    public void ImportCUOLauncherClick(object sender, RoutedEventArgs args)
    {
        if (!Utility.TryImportCUOProfiles())
        {
            viewModel.DangerNoticeString = "Failed to import CUO profiles, or no profiles found.";
            return;
        }
        LoadProfiles();
    }
    public void AutoInstallUpdatesClicked(object sender, RoutedEventArgs args)
    {
        LauncherSettings.GetLauncherSaveFile.AutoDownloadUpdates = viewModel.AutoApplyUpdates = !LauncherSettings.GetLauncherSaveFile.AutoDownloadUpdates;
    }
}


public class MainWindowViewModel : INotifyPropertyChanged
{
    private ObservableCollection<ProfileSelectorItem> profiles = new ObservableCollection<ProfileSelectorItem>();
    private bool showDownloadProgressBar = BuildInfo.IsDebug;
    private int downloadProgressBarPercent;
    private bool showDownloadAvailableButton = BuildInfo.IsDebug;
    private string remoteVersionString = string.Format(CONSTANTS.REMOTE_VERSION_FORMAT, "Checking...");
    private string localVersionString = "Local Version: Checking...";
    private string localLauncherVersionString = $"Launcher Version: {LauncherVersion.GetLauncherVersion().ToHumanReable()}";
    private string dangerNoticeString = BuildInfo.IsDebug ? "This is an example warning/info text" : string.Empty;
    private bool playButtonEnabled;
    private LauncherUpdateState launcherUpdateState;
    private string updateButtonString = string.Empty;
    private bool showLauncherUpdateButton = BuildInfo.IsDebug;
    private bool devChannelSelected;
    private bool mainChannelSelected;
    private bool dangerNoticeStringShowing = BuildInfo.IsDebug;
    private bool legacyChannelSelected;
    private bool autoApplyUpdates = LauncherSettings.GetLauncherSaveFile.AutoDownloadUpdates;
    private string newsContentString = "Gathering news...";
    private ObservableCollection<PRBuildMenuItem> prBuilds = new ObservableCollection<PRBuildMenuItem>();
    private bool showServerInfo;
    private bool serverHasIcon;
    private bool serverHasWebsite;
    private Bitmap? serverIconBitmap;
    private string serverWebsite = string.Empty;

    public string ServerWebsite
    {
        get => serverWebsite;
        set
        {
            serverWebsite = value;
            OnPropertyChanged(nameof(ServerWebsite));
        }
    }
    public bool ShowServerInfo
    {
        get => showServerInfo;
        set
        {
            showServerInfo = value;
            OnPropertyChanged(nameof(ShowServerInfo));
        }
    }
    public bool ServerHasIcon
    {
        get => serverHasIcon;
        set
        {
            serverHasIcon = value;
            OnPropertyChanged(nameof(ServerHasIcon));
        }
    }
    public bool ServerHasWebsite
    {
        get => serverHasWebsite;
        set
        {
            serverHasWebsite = value;
            OnPropertyChanged(nameof(ServerHasWebsite));
        }
    }
    public Bitmap? ServerIconBitmap
    {
        get => serverIconBitmap;
        set
        {
            serverIconBitmap = value;
            OnPropertyChanged(nameof(ServerIconBitmap));
        }
    }

    public ObservableCollection<PRBuildMenuItem> PRBuilds
    {
        get => prBuilds;
        set
        {
            prBuilds = value;
            OnPropertyChanged(nameof(PRBuilds));
        }
    }

    public ObservableCollection<ProfileSelectorItem> Profiles
    {
        get => profiles;
        set
        {
            profiles = value;
            OnPropertyChanged(nameof(Profiles));
        }
    }    public bool ShowDownloadProgressBar
    {
        get => showDownloadProgressBar;
        set
        {
            showDownloadProgressBar = value;
            OnPropertyChanged(nameof(ShowDownloadProgressBar));
        }
    }
    public int DownloadProgressBarPercent
    {
        get => downloadProgressBarPercent;
        set
        {
            downloadProgressBarPercent = value;
            if (downloadProgressBarPercent > 100)
                downloadProgressBarPercent = 100;
            if (downloadProgressBarPercent < 0)
                downloadProgressBarPercent = 0;
            OnPropertyChanged(nameof(DownloadProgressBarPercent));
        }
    }
    public bool AutoApplyUpdates
    {
        get => autoApplyUpdates; set
        {
            autoApplyUpdates = value;
            OnPropertyChanged(nameof(AutoApplyUpdates));
        }
    }
    public bool LegacyChannelSelected
    {
        get => legacyChannelSelected; set
        {
            legacyChannelSelected = value;
            OnPropertyChanged(nameof(LegacyChannelSelected));
        }
    }
    public bool DevChannelSelected
    {
        get => devChannelSelected; set
        {
            devChannelSelected = value;
            OnPropertyChanged(nameof(DevChannelSelected));
        }
    }
    public bool MainChannelSelected
    {
        get => mainChannelSelected; set
        {
            mainChannelSelected = value;
            OnPropertyChanged(nameof(MainChannelSelected));
        }
    }
    public bool ShowDownloadAvailableButton
    {
        get => showDownloadAvailableButton;
        set
        {
            showDownloadAvailableButton = value;
            OnPropertyChanged(nameof(ShowDownloadAvailableButton));
        }
    }
    public string RemoteVersionString
    {
        get => remoteVersionString; set
        {
            remoteVersionString = value;
            OnPropertyChanged(nameof(RemoteVersionString));
        }
    }
    public string LocalVersionString
    {
        get => localVersionString; set
        {
            localVersionString = value;
            OnPropertyChanged(nameof(LocalVersionString));
        }
    }
    public string LocalLauncherVersionString
    {
        get => localLauncherVersionString; set
        {
            localLauncherVersionString = value;
            OnPropertyChanged(nameof(LocalLauncherVersionString));
        }
    }
    public string DangerNoticeString
    {
        get => dangerNoticeString; set
        {
            dangerNoticeString = value;
            DangerNoticeStringShowing = !string.IsNullOrEmpty(value);
            OnPropertyChanged(nameof(DangerNoticeString));
        }
    }
    public bool DangerNoticeStringShowing
    {
        get => dangerNoticeStringShowing; set
        {
            dangerNoticeStringShowing = value;
            OnPropertyChanged(nameof(DangerNoticeStringShowing));
        }
    }
    public bool PlayButtonEnabled
    {
        get => playButtonEnabled; set
        {
            playButtonEnabled = value;
            OnPropertyChanged(nameof(PlayButtonEnabled));
            OnPropertyChanged(nameof(PlayButtonActive));
        }
    }

    /// <summary>A pending launcher update takes over the Play button until the launcher restarts into it.</summary>
    public LauncherUpdateState LauncherUpdateState
    {
        get => launcherUpdateState; set
        {
            launcherUpdateState = value;
            OnPropertyChanged(nameof(LauncherUpdateState));
            OnPropertyChanged(nameof(PlayButtonActive));
            OnPropertyChanged(nameof(PlayButtonText));
        }
    }

    /// <summary>Whether the Play button can be clicked, for playing or for the launcher update step it shows.</summary>
    public bool PlayButtonActive => launcherUpdateState switch
    {
        LauncherUpdateState.None => playButtonEnabled,
        LauncherUpdateState.Downloading => false,
        _ => true
    };

    /// <summary>The Play button's label, which names the launcher update step while one is pending.</summary>
    public string PlayButtonText => launcherUpdateState switch
    {
        LauncherUpdateState.Available => CONSTANTS.PLAY_BUTTON_UPDATE_LAUNCHER,
        LauncherUpdateState.Downloading => CONSTANTS.PLAY_BUTTON_UPDATING_LAUNCHER,
        LauncherUpdateState.ReadyToRestart => CONSTANTS.PLAY_BUTTON_RESTART_LAUNCHER,
        _ => CONSTANTS.PLAY_BUTTON_PLAY
    };
    public string UpdateButtonString
    {
        get => updateButtonString; set
        {
            updateButtonString = value;
            OnPropertyChanged(nameof(UpdateButtonString));
        }
    }
    public bool ShowLauncherUpdateButton
    {
        get => showLauncherUpdateButton; set
        {
            showLauncherUpdateButton = value;
            OnPropertyChanged(nameof(ShowLauncherUpdateButton));
        }
    }
    public string NewsContentString
    {
        get => newsContentString; set
        {
            newsContentString = value;
            OnPropertyChanged(nameof(NewsContentString));
        }
    }
    public MainWindowViewModel()
    {
        Profiles = new ObservableCollection<ProfileSelectorItem>() { new ProfileSelectorItem { Name = CONSTANTS.EDIT_PROFILES, IsEditProfiles = true } };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>An entry in the main window profile selector. Shows the icon of the matching public server when present.</summary>
public class ProfileSelectorItem : INotifyPropertyChanged
{
    private Bitmap? icon;

    public string Name { get; set; } = string.Empty;
    public bool IsEditProfiles { get; set; }

    public Bitmap? Icon
    {
        get => icon;
        set
        {
            if (ReferenceEquals(icon, value)) return;
            icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    public override string ToString() => Name;

    public event PropertyChangedEventHandler? PropertyChanged;
}