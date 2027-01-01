namespace FlipGuard.App;

/// <param name="IsMinimized">Start in the notification area, used by the logon task.</param>
/// <param name="IsDemo">Simulated game and sensors, to see every state without breaking anything.</param>
/// <param name="KeepsRights">Do not ask for administrator rights; library tracking stays off.</param>
internal sealed record StartOptions(bool IsMinimized, bool IsDemo, bool KeepsRights)
{
    public static StartOptions Parse(IReadOnlyCollection<string> arguments) => new(
        arguments.Contains("--minimized", StringComparer.OrdinalIgnoreCase),
        arguments.Contains("--demo", StringComparer.OrdinalIgnoreCase),
        arguments.Contains("--no-elevate", StringComparer.OrdinalIgnoreCase));
}
