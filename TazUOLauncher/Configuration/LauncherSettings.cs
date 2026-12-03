using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace TazUOLauncher;

internal class LauncherSettings
{
    public static LauncherSaveFile GetLauncherSaveFile { get; } = LauncherSaveFile.Get();
    public static Version LocalLauncherVersion { get; } = LauncherVersion.GetLauncherVersion();

    internal class LauncherSaveFile
    {
        /// <summary>Raised whenever a release must change the saved settings of existing installs.</summary>
        private const int CURRENT_SETTINGS_REVISION = 1;

        public string LastSelectedProfileName { get; set; } = string.Empty;
        public ReleaseChannel DownloadChannel { get; set; } = ReleaseChannel.MAIN;
        public bool AutoDownloadUpdates { get; set; } = true;

        /// <summary>The settings revision this file was last migrated to; older files are upgraded on load.</summary>
        public int SettingsRevision { get; set; }

        /// <summary>Loads launcher settings from the configured data directory, upgrading older files.</summary>
        public static LauncherSaveFile Get()
        {
            LauncherSaveFile settings = Load();
            settings.Migrate();
            return settings;
        }

        private static LauncherSaveFile Load()
        {
            try
            {
                var p = Path.Combine(PathHelper.DataPath, "launcherdata.json");
                if (File.Exists(p))
                {
                    return JsonSerializer.Deserialize<LauncherSaveFile>(File.ReadAllText(p)) ?? new LauncherSaveFile();
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
            }

            return new LauncherSaveFile();
        }

        /// <summary>Persists launcher settings to the configured data directory.</summary>
        public async Task Save()
        {
            await Task.Run(() =>
            {
                try
                {
                    var targetPath = Path.Combine(PathHelper.DataPath, "launcherdata.json");
                    var tempPath = targetPath + ".tmp";
                    
                    File.WriteAllText(tempPath, JsonSerializer.Serialize<LauncherSaveFile>(this));
                    File.Move(tempPath, targetPath, true);
                }
                catch (Exception e)
                {
                    Console.WriteLine(e);
                }
            });
        }
        /// <summary>
        /// Applies each revision's one-time change, so a player's later choice is never overridden again.
        /// The upgraded file is written by the next <see cref="Save"/>.
        /// </summary>
        private void Migrate()
        {
            // Revision 1: client updates install automatically, including on installs that saved it off.
            if (SettingsRevision < 1)
                AutoDownloadUpdates = true;

            SettingsRevision = CURRENT_SETTINGS_REVISION;
        }

        public LauncherSaveFile() { }
    }
}
