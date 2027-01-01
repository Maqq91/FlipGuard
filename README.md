# FlipGuard

PresentMon without the setup. Start FlipGuard and play: no command line, no options, no process to attach to.

It finds your game on its own, shows whether the frames go straight to the screen, and names the overlay that gets in their way. After every game it leaves a readable log with average FPS, 1% low and 0.1% low.

![FlipGuard during a game: frames go straight to the screen, with FPS, 1% low, 0.1% low, jitter, latency and a chart of frame times](docs/images/straight.png)

FlipGuard is free and open source under the [MIT License](LICENSE).

## Quick start

You need 64-bit Windows 10 (2004 or newer) or Windows 11.

1. Download the zip from [Releases](../../releases), unpack it and start `FlipGuard.exe`.
2. SmartScreen warns about it, because the file is not signed. Choose **More info**, then **Run anyway**. Smart App Control, which is on in some Windows 11 installations, blocks unsigned programs without that choice. FlipGuard does not run there yet.
3. Agree to administrator rights. FlipGuard measures with events that Windows shows only to administrators.
4. Play. A game that fills the monitor is found on its own. A game in a window you pick once from a list on the first page.

You can close the window of FlipGuard: it stays in the notification area. Want to look around first? `FlipGuard.exe --demo` walks through every state with a made-up game and needs no administrator rights.

## Why it exists

I made it for myself. Switching off NVIDIA Overlay and the hardware acceleration of Chrome and Spotify helped my games a lot, and I wanted to be sure that it stays that way. PresentMon can show it, but I was tired of its command line, its options and attaching it to the right process. FlipGuard does that part for me. It solved my problem, so here it is, in case you have the same one.

Claude wrote the code, the tests and this page, from my requirements and from measurements on my PC. Call it vibe coded if you like. The app asks for administrator rights, so do not take my word for it: the source is open, the tests run in public, GitHub builds every release from this source, and you can build it yourself.

## What it tells you

| Color | Meaning |
| --- | --- |
| Green | Frames go straight to the screen, and nothing interferes. |
| Yellow | Frames go straight, but something runs next to the game. Also shown when FlipGuard cannot measure, or when a setting you wanted off is on again. |
| Red | Frames are copied or composed by DWM, the part of Windows that draws the desktop. The app lists the causes and the setting to change. |
| Gray | No game, the game is in the background, or the first seconds of a measurement. |

Missing data is never green.

![The same game with a window above it: frames take a detour through DWM, and FlipGuard names the window](docs/images/detour.png)

It finds overlays in four ways: windows above the game, libraries loaded into the game, programs that draw through the GPU at the same time, and known tools that run in the background. It knows more than 30 products by name, among them NVIDIA Overlay, Steam, Discord, RTSS, OBS, Overwolf, Game Bar, ReShade and SimHub, and shows unknown ones by the name of their program.

It can also watch settings that tend to come back after an update, such as NVIDIA Overlay or hardware acceleration in Chrome, Edge, Brave, Spotify, Discord and Steam. It reads them and warns you. It never changes them.

## A log after every game

Every game gets a text file, and all games together get one table, `All games.csv`, that opens in Excel. Press **Log** next to a game or **Open game logs** in the Sessions tab.

```text
Nightlap
31 December 2026, 21:00 to 21:02, 2 min measured

FPS
  Average                        316.2
  1% low                         167.6     average of the slowest 1% of frames
  0.1% low                       103.6     average of the slowest 0.1% of frames

Frames
  Longest frame                  27.4 ms
  Hitches                        17        frames over 2.5 times longer than usual
  Jitter                         0.22 ms   average change from one frame to the next
  Latency                        2.1 ms    from the start of a frame to the screen

Way to the screen
  Mode                           Independent Flip
  Straight to the screen         85.4%
  G-SYNC on                      85.4% of the time
  FPS within the refresh range   100% of the time
  Monitor                        Demo 27Q, 2560 × 1440, 360 Hz, DisplayPort 1

Next to the game
  StatsWidget: window above the game, 14.5% of the time

What happened
  21:01:30  StatsWidget: window above the game
  21:01:32  Frames go through DWM. StatsWidget lies above the game.
  21:01:53  Straight to the screen again
  21:02:20  Focus went to explorer.exe

Minute by minute
    Time  Average  1% low  0.1% low  Longest frame  Hitches
   21:00    319.8   285.0     175.9        15.9 ms        4
   21:01    311.6   159.2      77.6        27.4 ms       12
   21:02    320.2   293.7     212.6        11.9 ms        1
```

Time in other windows does not count, but loading screens do. The last table shows which minute a low came from.

Play with and without an overlay, and the Sessions tab puts the two side by side:

![Table that compares sessions with and without an overlay: FPS, 1% low, 0.1% low, jitter, latency, hitches](docs/images/sessions.png)

### How the numbers are made

- **Average FPS**: rendered frames divided by their time.
- **1% low, 0.1% low**: the average frame rate of the slowest 1% and 0.1% of frames. Some tools show the 99th percentile under the same name, which comes out higher.
- **Jitter**: how much the length of a frame changes from one to the next, hitches left out.
- **Hitch**: a frame that stays on the screen over 2.5 times longer than usual.
- **Latency**: from the moment the game starts a frame until the screen shows it. This is not click-to-photon latency: mouse and monitor are not in it.

The lows are accurate to half a percent. To check them, press **Record 60 s to CSV**: you get every frame in PresentMon's own format, ready for a spreadsheet or for scripts made for PresentMon.

## Presentation modes

| Name in PresentMon | What happens | Verdict |
| --- | --- | --- |
| Hardware: Independent Flip | Flip model, the game swaps the screen buffer without DWM | good |
| Hardware Composed: Independent Flip | Flip model on a hardware plane of its own (MPO) | good |
| Hardware: Legacy Flip | Classic exclusive fullscreen. Only the name is legacy, DWM is bypassed too | good |
| Composed: Flip | Flip model, but DWM composes the frames | bad |
| Composed: Copy with GPU GDI, Composed: Copy with CPU GDI | Old blt model in a window | bad |
| Hardware: Legacy Copy to front buffer | Exclusive fullscreen with the old blt model | bad |

A raw PresentMon file can show `Composed: Flip` although the game runs clean. PresentMon gives every frame of the flip model this label first and corrects it once the frame is on its way to the screen. At 700 FPS on a 360 Hz monitor many frames are dropped before that and keep the wrong label. FlipGuard judges only frames that reached the screen.

## FlipGuard or PresentMon?

FlipGuard is a light front end for PresentMon. Intel's open-source command line tool is its sensor, and the release brings it along. FlipGuard does what you would otherwise do by hand:

- It finds the game and starts PresentMon for it with the right options.
- It explains the presentation mode and names what causes a detour.
- It sums up every game in a log, so there is no CSV to work through.

It leaves out the rest of the PresentMon app, so there is nothing to install, no service and no overlay in your game. The tool starts with the game and stops half a minute after it, GPU and input tracking stay off, and the last tab shows how much of the processor the measurement takes on your PC.

Use something else when you need more:

- [PresentMon](https://github.com/GameTechDev/PresentMon) for GPU load, clocks, temperatures and an overlay inside the game.
- [CapFrameX](https://github.com/CXWorld/CapFrameX) for benchmarks with controlled runs, charts and reports.
- [ZeroHook](https://github.com/GS-ZeroHook/ZeroHook) to keep overlay libraries out of games. FlipGuard only tells you about them.

## What it cannot tell

- **Whether G-SYNC Pulsar is working right now.** NVIDIA has no public interface for that. FlipGuard shows the two conditions: G-SYNC is on, and the FPS are within the range of Pulsar. If you changed *Pulsar Low FPS* in the menu of your monitor, enter the same number in the options.
- **What an overlay built into the game costs.** FlipGuard sees only what comes from outside the game.
- **The state of FreeSync.** Frames, modes and overlays come from Windows and do not depend on the graphics card, but the state of variable refresh is read from the NVIDIA driver only.

So far FlipGuard has run on one real PC, with Windows 11, an NVIDIA card and a 360 Hz monitor. AMD and Intel cards are untested. Reports are welcome, good ones too.

## Is it safe?

**For your game account:** FlipGuard does not read the memory of a game, load anything into it or hook anything. It listens to events that Windows publishes, asks Windows for the names of running programs, and looks at the order of windows on the desktop. No anti-cheat vendor has approved it, so the decision is yours.

**For your PC:**

- Releases are built by GitHub Actions from the public source, and every zip carries a signed statement of that. To check it: `gh attestation verify <zip> --repo Maqq91/FlipGuard`.
- PresentMon is pinned to one version and its SHA-256. FlipGuard checks the file before every start and locks it while it runs. Otherwise any program could swap it and gain administrator rights.
- **Start with Windows** copies FlipGuard to `C:\Program Files\FlipGuard`, where ordinary programs cannot change it, and adds a task in Task Scheduler. That is why no UAC prompt appears at logon.
- FlipGuard goes online only when you press a button for it, and it sends nothing anywhere.

Everything it stores is in `%LOCALAPPDATA%\FlipGuard`: `games` with the logs, `sessions` with the same data for the app, `recordings`, and the settings. The files are named after the time and the game. To remove a game for good, delete its file in both `games` and `sessions`, otherwise the log is written again.

**To uninstall**, switch off **Start with Windows**, quit FlipGuard from the notification area, and delete `C:\Program Files\FlipGuard` and `%LOCALAPPDATA%\FlipGuard`.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test tests/FlipGuard.Tests
dotnet run --project src/FlipGuard.App -- --demo
dotnet publish src/FlipGuard.App -c Release -r win-x64 -p:BundlePresentMon=true -o artifacts/FlipGuard
```

[CONTRIBUTING.md](CONTRIBUTING.md) explains how the code is organized and how to add an overlay. The app speaks English and Polish, and another language takes one file.

FlipGuard is not affiliated with Intel, Microsoft, NVIDIA or any other company named here. Their names belong to them. Licenses of everything it contains: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
