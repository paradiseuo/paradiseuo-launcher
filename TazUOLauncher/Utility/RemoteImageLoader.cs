using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace TazUOLauncher;

/// <summary>
/// Downloads and caches remote images by URL so the same image is only fetched once, shared between
/// server presets, profiles and backgrounds. Avalonia's decoder handles the common web formats
/// (png, jpg, gif, bmp, webp) so no extension filtering is needed.
/// </summary>
internal static class RemoteImageLoader
{
    private static readonly HttpClient HttpClient = CreateClient();
    private static readonly Dictionary<string, Bitmap> cache = new(StringComparer.OrdinalIgnoreCase);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", "TazUOLauncher");
        client.Timeout = TimeSpan.FromSeconds(15);
        return client;
    }

    /// <summary>Loads (and caches) the image for the URL. Returns null when the URL is empty or loading fails.</summary>
    public static async Task<Bitmap?> LoadAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (cache.TryGetValue(url, out var cached)) return cached;

        try
        {
            byte[] data = await HttpClient.GetByteArrayAsync(url);
            using var stream = new MemoryStream(data);
            var bitmap = new Bitmap(stream);
            cache[url] = bitmap;
            return bitmap;
        }
        catch (Exception e)
        {
            Console.WriteLine($"Failed to load image '{url}': {e.Message}");
            return null;
        }
    }
}
