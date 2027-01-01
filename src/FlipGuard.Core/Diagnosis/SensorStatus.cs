namespace FlipGuard.Core.Diagnosis;

public enum SensorState
{
    Off,
    Starting,
    Running,
    Failed,
}

/// <summary>What a sensor has to say. The app turns it into a sentence in the language of the user.</summary>
public enum SensorNote
{
    Off,
    Starting,
    MeasuringFrames,
    WatchingLibraries,
    ReadingVrr,
    Simulated,

    NeedsAdministrator,
    ToolMissing,
    ToolModified,
    ToolStopped,
    SessionStopped,
    NoNvidiaDriver,
    DriverTooOld,
    DriverRefused,
    Broken,
}

/// <param name="Detail">
/// Technical detail in English, such as an exit code or the text of an exception. Shown after the translated note.
/// </param>
public sealed record SensorStatus(SensorState State, SensorNote Note, string? Detail = null)
{
    public static SensorStatus Off { get; } = new(SensorState.Off, SensorNote.Off);

    public static SensorStatus Failed(SensorNote note, string? detail = null) => new(SensorState.Failed, note, detail);
}
