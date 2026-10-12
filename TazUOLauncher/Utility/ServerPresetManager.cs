using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace TazUOLauncher;

/// <summary>
/// Fetches the list of selectable server presets from the community maintained repo
/// (<see cref="CONSTANTS.SERVER_PRESETS_URL"/>). Keeping the list in a separate repo lets
/// server owners add/update their own entry through a pull request without a launcher release.
/// Falls back to a small built-in list when the remote list can't be reached.
/// </summary>
internal static class ServerPresetManager
{
    private static readonly HttpClient HttpClient = CreateClient();
    private static Task<List<ServerPreset>>? loadingTask;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", "TazUOLauncher");
        client.Timeout = TimeSpan.FromSeconds(15);
        return client;
    }

    /// <summary>Loads the presets once and caches the result for subsequent callers.</summary>
    public static Task<List<ServerPreset>> GetPresetsAsync()
    {
        return loadingTask ??= LoadPresetsAsync();
    }

    /// <summary>Finds the public server entry matching the given address and port, or null when none matches.</summary>
    public static ServerPreset? FindByServer(IEnumerable<ServerPreset> presets, string? ip, int port)
    {
        if (string.IsNullOrWhiteSpace(ip)) return null;

        foreach (var preset in presets)
        {
            if (preset.Port == port && string.Equals(preset.IP.Trim(), ip.Trim(), StringComparison.OrdinalIgnoreCase))
                return preset;
        }

        return null;
    }

    /// <summary>Loads the presets and finds the public server entry matching the given address and port.</summary>
    public static async Task<ServerPreset?> FindByServerAsync(string? ip, int port)
    {
        return FindByServer(await GetPresetsAsync(), ip, port);
    }

    private static async Task<List<ServerPreset>> LoadPresetsAsync()
    {
        try
        {
            string json = await HttpClient.GetStringAsync(CONSTANTS.SERVER_PRESETS_URL);
            var presets = JsonSerializer.Deserialize<List<ServerPreset>>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (presets != null)
            {
                presets.RemoveAll(p => string.IsNullOrWhiteSpace(p.Name));
                if (presets.Count > 0)
                {
                    // Presets are returned immediately; icons stream in afterwards so a slow/oversized
                    // image never delays the list itself.
                    _ = LoadIconsAsync(presets);
                    return presets;
                }
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"Failed to load server presets: {e}");
        }

        return DefaultPresets();
    }

    /// <summary>
    /// Downloads and decodes each preset icon via the shared <see cref="RemoteImageLoader"/>. Failed
    /// icons are skipped.
    /// </summary>
    private static async Task LoadIconsAsync(List<ServerPreset> presets)
    {
        foreach (var preset in presets)
        {
            if (string.IsNullOrWhiteSpace(preset.Icon)) continue;

            var bitmap = await RemoteImageLoader.LoadAsync(preset.Icon);
            if (bitmap != null)
                await Dispatcher.UIThread.InvokeAsync(() => preset.IconBitmap = bitmap);
        }
    }

    /// <summary>Used when the remote list can't be reached so players still get the common servers.</summary>
    private static List<ServerPreset> DefaultPresets()
    {
        return new List<ServerPreset>()
        {
            new ServerPreset { Name = "UO Memento", IP = "uo-memento.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "Insane UO", IP = "play.insaneuo.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "Eventine", IP = "shard.uoeventine.net", Port = 2593, Encryption = false },
            new ServerPreset { Name = "UO Alive", IP = "login.uoalive.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "Unchained", IP = "login.patchuo.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "Faerham Citadel", IP = "play.uorealms.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "Dawn of Ages: Reborn", IP = "dawnofagesreborn.servegame.com", Port = 2593, Encryption = false },
            new ServerPreset { Name = "OSI", IP = "75.2.70.184", Port = 7776, Encryption = true },
        };
    }
}
