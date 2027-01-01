using System.Diagnostics;
using System.Globalization;

// Stands in for PresentMon in tests: same arguments, same CSV layout, same way of being stopped.
// The scenario comes from FAKE_PRESENTMON: "clean", "composed", "denied", "crash", "format", or "auto", which composes the frames
// for as long as a process called "NVIDIA Overlay" runs.
int sessionArgument = Array.IndexOf(args, "--session_name");
string session = sessionArgument >= 0 ? args[sessionArgument + 1] : "PresentMon";
string stopFile = Path.Combine(Path.GetTempPath(), $"fake-presentmon-{session}.stop");

if (args.Contains("--terminate_existing_session"))
{
    File.WriteAllText(stopFile, "");
    return 0;
}

File.Delete(stopFile);
string scenario = Environment.GetEnvironmentVariable("FAKE_PRESENTMON") ?? "clean";
const string Game = "cs2";
int pid = Process.GetProcessesByName(Game).FirstOrDefault()?.Id ?? 4242;
switch (scenario)
{
    case "denied":
        Console.Error.WriteLine("error: failed to start trace session: access denied.");
        return 6;
    case "crash":
        Console.Error.WriteLine("error: something broke");
        return 3;
}

if (scenario == "format")
{
    Console.WriteLine("Application,ProcessID,SomethingNew");
}

Console.WriteLine(
    "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,VidPnSourceId,LayerIndex,AllowsTearing,PresentMode,"
    + "TimeInSeconds,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed,"
    + "CPUStartTimeInSeconds,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAnimationError,AnimationTime,MsFlipDelay,PresentId");
bool isComposed = scenario == "composed";
for (int frame = 0; !File.Exists(stopFile); frame++)
{
    if (scenario == "auto" && frame % 100 == 0)
    {
        isComposed = Process.GetProcessesByName("NVIDIA Overlay").Length > 0;
        pid = Process.GetProcessesByName(Game).FirstOrDefault()?.Id ?? pid;
    }

    string mode = isComposed ? "Composed: Flip" : "Hardware: Independent Flip";
    string time = (frame * 0.004).ToString("0.0000", CultureInfo.InvariantCulture);
    Console.WriteLine($"{Game}.exe,{pid},0x1F00A2B0,DXGI,0,512,0,0,1,{mode},{time},NA,4.0000,4.0000,0.0500,0.9000,3.1000,{time},4.0000,3.9000,0.1000,NA,1.0000,NA,{frame}");
    if (frame % 25 == 0)
    {
        Thread.Sleep(20);
    }
}

return 0;
