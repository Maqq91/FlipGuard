using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlipGuard.Core.Sessions;

/// <summary>
/// Keeps sessions as one JSON file each, so a damaged file never costs more than one session. The files are named after
/// the time and the game, because people look into this folder too.
/// </summary>
public sealed class SessionStore(string directory)
{
    /// <summary>Writes Polish letters as they are. The files are meant to be opened by a person too.</summary>
    private static readonly SessionJson Json =
        new(new JsonSerializerOptions(SessionJson.Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private readonly Lock _gate = new();

    /// <summary>File names without extension, by session id.</summary>
    private readonly Dictionary<string, string> _names = [];

    private bool _hasCheckedOldNames;

    public string Folder { get; } = directory;

    public void Save(SessionRecord session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_gate)
        {
            Directory.CreateDirectory(Folder);
            if (!_names.TryGetValue(session.Id, out string? name))
            {
                name = FreeNameFor(session);
            }

            string temporary = PathOf(name) + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(session, Json.SessionRecord));
            File.Move(temporary, PathOf(name), overwrite: true);
            _names[session.Id] = name;
        }
    }

    /// <summary>Newest first. Unreadable files and copies of a session are skipped.</summary>
    public IReadOnlyList<SessionRecord> Load(int maximum = int.MaxValue)
    {
        lock (_gate)
        {
            if (!Directory.Exists(Folder))
            {
                return [];
            }

            RenameOldFiles();
            var sessions = new Dictionary<string, SessionRecord>();
            foreach (string name in Directory.EnumerateFiles(Folder, "*.json")
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .OrderDescending(StringComparer.Ordinal)
                .Take(maximum))
            {
                if (Read(name) is { } session && sessions.TryAdd(session.Id, session))
                {
                    _names[session.Id] = name;
                }
            }

            return [.. sessions.Values.OrderByDescending(session => session.StartedAt)];
        }
    }

    public SessionRecord Rate(SessionRecord session, ImageRating? rating)
    {
        ArgumentNullException.ThrowIfNull(session);
        var rated = session with { Rating = rating };
        Save(rated);
        return rated;
    }

    /// <summary>The file name of a loaded or saved session without its extension. The readable log uses it too.</summary>
    public string NameOf(SessionRecord session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_gate)
        {
            return _names.TryGetValue(session.Id, out string? name) ? name : ReadableName(session);
        }
    }

    /// <summary>Versions before 1.2 named the files after the session id, which is only a row of digits.</summary>
    private void RenameOldFiles()
    {
        if (_hasCheckedOldNames)
        {
            return;
        }

        _hasCheckedOldNames = true;
        foreach (string id in Directory.GetFiles(Folder, "*Z.json").Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal))
        {
            if (Read(id) is { } session && session.Id == id)
            {
                try
                {
                    File.Move(PathOf(id), PathOf(FreeNameFor(session)));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The old name stays until the next start. The session is read all the same.
                }
            }
        }
    }

    private SessionRecord? Read(string name)
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(PathOf(name)), Json.SessionRecord);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // One broken file must not hide the rest of the history.
            return null;
        }
    }

    /// <summary>Two games that start within a minute get a number.</summary>
    private string FreeNameFor(SessionRecord session)
    {
        string name = ReadableName(session), free = name;
        for (int number = 2; File.Exists(PathOf(free)); number++)
        {
            free = $"{name} ({number})";
        }

        return free;
    }

    /// <summary>Date first, so that the folder sorts itself.</summary>
    private static string ReadableName(SessionRecord session) =>
        string.Create(CultureInfo.InvariantCulture, $"{session.StartedAt.ToLocalTime():yyyy-MM-dd HH-mm} {FileNames.Safe(session.Game)}");

    private string PathOf(string name) => Path.Combine(Folder, name + ".json");
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    UseStringEnumConverter = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SessionRecord))]
internal sealed partial class SessionJson : JsonSerializerContext;
