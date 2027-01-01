# Contributing

Bug reports, measurements from other PCs and pull requests are welcome.

Good first steps:

- Run FlipGuard on an AMD or Intel graphics card and tell us what it shows. Both are untested, so even "works here" helps.
- Add an overlay or launcher that FlipGuard shows only by the name of its program.
- Add your language.

## Report a problem

Press **Save diagnostic report** in the last tab, read the file, and attach it to the issue. It names running programs and the titles of windows that stay on top, so remove what you do not want to show.

## Change the code

```powershell
dotnet test tests/FlipGuard.Tests
dotnet run --project src/FlipGuard.App -- --demo
```

The tests need no game, no administrator rights and no Windows desktop. Warnings are errors.

Code written with AI is welcome, most of FlipGuard was made that way. What counts is that you ran it, that the tests pass, and that you can say in your own words what changes and why.

| Project | What is in it |
| --- | --- |
| `src/FlipGuard.Core` | All decisions, without Windows and without sentences: modes, frame statistics, game and overlay detection, verdict, sessions |
| `src/FlipGuard.Windows` | Sensors: windows, ETW, PresentMon, NVAPI, registry, Task Scheduler |
| `src/FlipGuard.App` | Window, notification area, texts, logs, demo |
| `tests/FlipGuard.Tests` | Tests on real PresentMon traces, simulated sessions and the real window without a screen |
| `tests/FakePresentMon` | A stand-in for PresentMon that misbehaves on request |

Three rules keep FlipGuard trustworthy:

1. **Missing data is never green.** When something cannot be measured, say so.
2. **Stay out of the game.** No injection, no hooks, no reading of its memory.
3. **Do not become an overlay.** FlipGuard draws without the GPU and shows no notifications while a game runs, because a notification would be a window above the game.

## Common changes

**Add an overlay:** one entry in `src/FlipGuard.Core/Overlays/OverlayCatalog.cs` with the names of its processes and libraries, and one line in `ProductAdvice` in `src/FlipGuard.App/Localization/Texts.cs` that says where to switch it off.

**Add a language:** a class like `src/FlipGuard.App/Localization/PolishTexts.cs`, a value in `UiLanguage`, and a line in `Texts.For`. What you leave out stays English.

**Move to a newer PresentMon:** the record in `src/FlipGuard.Core/Presentation/PresentMonRelease.cs` and the values in `src/FlipGuard.App/PresentMon.targets`. GitHub shows the SHA-256 next to the file of the release. A test compares both places.

**Refresh the pictures of the README:** run the tests with the environment variable `FLIPGUARD_SCREENS` set to a folder, and copy `straight.png`, `detour.png` and `sessions.png` to `docs/images`.

## Release

1. Set the version in `Directory.Build.props` and describe it in `CHANGELOG.md`.
2. Push a tag with the same version, for example `v1.2.0`.

GitHub Actions then runs the tests, builds the zip, signs its provenance and publishes the release.
