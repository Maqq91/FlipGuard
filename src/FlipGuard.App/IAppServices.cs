using FlipGuard.App.Localization;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App;

/// <summary>Everything the UI can ask for. The real one talks to Windows, the demo one simulates it.</summary>
internal interface IAppServices : IDisposable
{
    MonitorEngine Engine { get; }

    SettingsStore Settings { get; }

    SessionStore Sessions { get; }

    FrameRecording Recording { get; }

    /// <summary>Writes the readable logs again after a game, a rating or a change of the language.</summary>
    void UpdateLog(Texts text);

    /// <summary>The readable log of one game, or the folder with the logs of all games.</summary>
    string LogOf(SessionRecord? session = null);

    /// <summary>Null when autostart does not apply, for example in the demo.</summary>
    bool? IsAutostartOn { get; }

    void Start();

    Task DownloadCaptureToolAsync(CancellationToken cancellationToken);

    /// <summary>Installs or removes the logon task. Throws with a readable message when Windows refuses.</summary>
    Task SetAutostartAsync(bool enabled);

    /// <summary>Brings an older copy that starts with Windows up to this version. Returns true when there was one.</summary>
    bool UpdateAutostartCopy();

    void PlaySound(AlertKind kind);

    /// <summary>Writes the diagnostic report and returns its path.</summary>
    string SaveReport(EngineSnapshot? snapshot);

    /// <summary>Opens a file, a folder or a web page with the program Windows uses for it.</summary>
    void Open(string target);

    /// <summary>Opens the folder of a file with the file selected.</summary>
    void Reveal(string file);
}
