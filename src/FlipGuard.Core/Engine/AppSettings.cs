using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlipGuard.Core.Engine;

public enum UiLanguage
{
    /// <summary>The language of Windows when there is a translation, English otherwise.</summary>
    Automatic,
    English,
    Polish,
}

public sealed record AppSettings
{
    public UiLanguage Language { get; init; }

    /// <summary>Always treated as games, also in a window. Other games are recognised by a fullscreen window with frames.</summary>
    public IReadOnlyList<string> Games { get; init; } = [];

    /// <summary>Never treated as games, on top of the built-in list of browsers, players and editors.</summary>
    public IReadOnlyList<string> NeverGames { get; init; } = [];

    /// <summary>Keys of overlays the user wants to keep.</summary>
    public IReadOnlyList<string> AcceptedOverlays { get; init; } = [];

    /// <summary>Ids of settings that should stay off. Empty until the user picks some: nobody asked for a warning yet.</summary>
    public IReadOnlyList<string> WatchedSettings { get; init; } = [];

    public bool SoundOnDetour { get; init; } = true;

    public bool SoundOnCaution { get; init; }

    /// <summary>
    /// "Pulsar Low FPS" from the menu of the monitor: 90 by default, 75 at the lowest. Pulsar is off at this rate and below.
    /// </summary>
    public double PulsarLowFps { get; init; } = 90;

    /// <summary>Null as long as the name of the monitor decides.</summary>
    public bool? HasPulsar { get; init; }
}

public sealed class SettingsStore
{
    private readonly Lock _gate = new();
    private readonly string _path;
    private volatile AppSettings _current;

    public SettingsStore(string path)
    {
        _path = path;
        _current = Read(path);
    }

    public event Action<AppSettings>? Changed;

    public AppSettings Current => _current;

    public string FilePath => _path;

    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        AppSettings updated;
        lock (_gate)
        {
            updated = change(_current);
            _current = updated;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            string temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated, SettingsJson.Default.AppSettings));
            File.Move(temporary, _path, overwrite: true);
        }

        Changed?.Invoke(updated);
        return updated;
    }

    private static AppSettings Read(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJson.Default.AppSettings) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    UseStringEnumConverter = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
