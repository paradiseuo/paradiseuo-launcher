using System.ComponentModel;
using System.Text.Json.Serialization;
using Avalonia.Media.Imaging;

namespace TazUOLauncher;

/// <summary>
/// A selectable server preset, loaded from the community maintained server presets repo
/// (<see cref="CONSTANTS.SERVER_PRESETS_URL"/>). Server owners edit servers.json there and
/// submit a pull request to add or update their entry.
/// </summary>
public class ServerPreset : INotifyPropertyChanged
{
    private Bitmap? iconBitmap;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("ip")]
    public string IP { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; set; } = 2593;

    [JsonPropertyName("encryption")]
    public bool Encryption { get; set; }

    /// <summary>Server website. Currently surfaced as a "Visit Server Website" link, reserved for future use.</summary>
    [JsonPropertyName("website")]
    public string Website { get; set; } = string.Empty;

    /// <summary>Server icon URL. Supports any format Avalonia can decode, including png and jpg.</summary>
    [JsonPropertyName("icon")]
    public string Icon { get; set; } = string.Empty;

    /// <summary>Optional main window background image URL. Supports any format Avalonia can decode.</summary>
    [JsonPropertyName("background")]
    public string Background { get; set; } = string.Empty;

    /// <summary>The decoded icon, populated asynchronously after the preset list loads. Not part of the JSON.</summary>
    [JsonIgnore]
    public Bitmap? IconBitmap
    {
        get => iconBitmap;
        set
        {
            if (ReferenceEquals(iconBitmap, value)) return;
            iconBitmap = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconBitmap)));
        }
    }

    public override string ToString() => Name;

    public event PropertyChangedEventHandler? PropertyChanged;
}
