using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlipGuard.Core.Guard;

/// <summary>Pure parsers for the settings files of other programs.</summary>
public static partial class SettingReaders
{
    /// <summary>
    /// Chromium keeps the switch in "Local State" as hardware_acceleration_mode.enabled and writes it only after the
    /// first change, so a missing key means the default: on.
    /// </summary>
    public static bool? ChromiumHardwareAcceleration(string localState)
    {
        try
        {
            using var document = JsonDocument.Parse(localState);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return !document.RootElement.TryGetProperty("hardware_acceleration_mode", out var mode)
                || mode.ValueKind != JsonValueKind.Object
                || !mode.TryGetProperty("enabled", out var enabled)
                || enabled.ValueKind != JsonValueKind.False;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Discord keeps a top-level boolean, spelled differently over the years. Null when there is none: unlike Chromium,
    /// its default is not documented, and a guess must not raise a warning.
    /// </summary>
    public static bool? DiscordHardwareAcceleration(string settings)
    {
        try
        {
            using var document = JsonDocument.Parse(settings);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Replace("_", "", StringComparison.Ordinal).Contains("hardwareAcceleration", StringComparison.OrdinalIgnoreCase))
                {
                    return property.Value.ValueKind != JsonValueKind.False;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Spotify keeps key=value lines in its "prefs" files. Null when the switch is not among them.</summary>
    public static bool? SpotifyHardwareAcceleration(string prefs)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        var match = SpotifyAccelerationLine().Match(prefs);
        return match.Success ? !match.Groups["value"].Value.Equals("false", StringComparison.OrdinalIgnoreCase) : null;
    }

    /// <summary>Windows stores graphics defaults as "Name=1;Other=0;".</summary>
    public static bool? DirectXSwitch(string? settings, string name)
    {
        foreach (string pair in (settings ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return parts[1] == "1";
            }
        }

        return null;
    }

    [GeneratedRegex(@"^\s*[\w.\-]*hardware[._\-]?acceleration[\w.\-]*\s*=\s*""?(?<value>\w+)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SpotifyAccelerationLine();
}
