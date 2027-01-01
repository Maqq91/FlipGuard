using System.Globalization;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Localization;

internal sealed class PolishTexts : Texts
{
    public override CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("pl-PL");

    public override string TabNow => "Teraz";

    public override string TabSettings => "Pilnowane ustawienia";

    public override string TabSessions => "Sesje";

    public override string TabOptions => "Czujniki i opcje";

    public override string TrayOpen => "Otwórz FlipGuard";

    public override string TrayQuit => "Zakończ";

    public override string Game => "gra";

    public override string Screen => "ekran";

    public override string Headline(Verdict verdict) => verdict.Reason switch
    {
        VerdictReason.WaitingForGame => "Czekam na grę",
        VerdictReason.ToolMissing => $"Brakuje programu {verdict.MissingTool}",
        VerdictReason.SettingsDrifted => "Zanim zagrasz, sprawdź ustawienia",
        VerdictReason.GameInBackground => "Gra w tle",
        VerdictReason.CollectingFrames => "Sprawdzam",
        VerdictReason.SensorFailed => "Nie mierzę",
        VerdictReason.NoFrames => "Nie widzę klatek",
        VerdictReason.NothingDisplayed => "Klatki nie trafiają na ekran",
        VerdictReason.UnknownMode => "Nieznany tryb prezentacji",
        VerdictReason.DirectNextToOthers => "Prosto na ekran, ale coś działa obok",
        VerdictReason.PartlyComposed => "Część klatek idzie przez DWM",
        VerdictReason.Composed => verdict.Mode switch
        {
            PresentMode.HardwareLegacyCopy => "Gra kopiuje każdą klatkę",
            PresentMode.ComposedFlip => "Klatki idą objazdem przez DWM",
            _ => "Stary model blt, klatki składa DWM",
        },
        _ => "Klatki idą prosto na ekran",
    };

    public override string Detail(Verdict verdict) => verdict.Reason switch
    {
        VerdictReason.WaitingForGame => "Uruchom ją na pełnym ekranie, pomiar ruszy sam.",
        VerdictReason.ToolMissing => "To nim mierzę klatki. Bez niego nie powiem, jak trafiają na ekran.",
        VerdictReason.SettingsDrifted => $"Włączone, a miało być wyłączone: {string.Join("; ", verdict.Settings.Select(SettingName))}.",
        VerdictReason.GameInBackground => "Pomiar ruszy, gdy wrócisz do gry.",
        VerdictReason.CollectingFrames => "Zbieram pierwsze klatki.",
        VerdictReason.NoFrames => "Gra jest na pierwszym planie, ale PresentMon nie zgłasza jej klatek.",
        VerdictReason.NothingDisplayed => "Gra renderuje, ale żadna klatka nie została wyświetlona.",
        VerdictReason.Direct => "Żadna nakładka nie jest aktywna.",
        VerdictReason.DirectStartedEarlier => "Nie widzę nakładek, ale gra ruszyła przed FlipGuard. Uruchom ją ponownie, żeby sprawdzić też jej biblioteki.",
        VerdictReason.DirectLibrariesUnknown => "Nie widzę okien nad grą. Bibliotek w jej procesie nie mogę sprawdzić.",
        VerdictReason.PartlyComposed => Format($"{verdict.DirtyShare:P0} klatek z ostatnich sekund nie poszło prosto na ekran."),
        _ => base.Detail(verdict),
    };

    public override string LastResult(Verdict last) => $"Ostatni wynik: {Headline(last)}. Pomiar ruszy, gdy wrócisz do gry.";

    protected override string Company(OverlayKind kind, string names) => kind switch
    {
        OverlayKind.WindowAbove => $"Nad grą: {names}.",
        OverlayKind.LoadedIntoGame => $"W procesie gry: {names}.",
        OverlayKind.DrawsOnGpu => $"Równolegle rysuje: {names}.",
        _ => $"W tle działa: {names}.",
    };

    public override string ModeLabel(PresentMode mode) => mode switch
    {
        PresentMode.HardwareComposedIndependentFlip => "Independent Flip przez MPO",
        PresentMode.HardwareLegacyCopy => "Exclusive fullscreen z kopiowaniem",
        PresentMode.ComposedCopyGpu => "Stary model blt",
        PresentMode.ComposedCopyCpu => "Stary model blt z GDI",
        PresentMode.Unknown => "Nieznany tryb",
        _ => base.ModeLabel(mode),
    };

    public override string ModeExplanation(PresentMode mode) => mode switch
    {
        PresentMode.HardwareIndependentFlip => "Flip model. Gra sama podmienia bufor ekranu, DWM nie bierze w tym udziału.",
        PresentMode.HardwareComposedIndependentFlip => "Flip model. Gra ma własną płaszczyznę sprzętową, więc DWM nie składa jej klatek.",
        PresentMode.HardwareLegacyFlip => "PresentMon nazywa to Legacy Flip, ale nazwa myli: gra ma ekran na wyłączność i też omija DWM.",
        PresentMode.HardwareLegacyCopy => "Stary model blt: gra ma ekran na wyłączność, ale kopiuje każdą klatkę zamiast ją podmienić.",
        PresentMode.ComposedFlip => "Flip model, ale klatki składa DWM. Dochodzi opóźnienie, a gra traci bezpośredni dostęp do ekranu.",
        PresentMode.ComposedCopyGpu => "Klatka jest kopiowana do powierzchni okna i dopiero potem składana przez DWM.",
        PresentMode.ComposedCopyCpu => "Klatka jest kopiowana, łączona z grafiką GDI i dopiero potem składana przez DWM.",
        _ => "PresentMon nie rozpoznał ścieżki tych klatek.",
    };

    public override string WhatCausesIt => "Co to powoduje";

    public override string CauseTitle(CauseKind kind, string? window, int monitors) => kind switch
    {
        CauseKind.WindowAbove => $"Nad grą leży {window}",
        CauseKind.MultiplaneOverlayDisabled => "MPO jest wyłączone w rejestrze",
        CauseKind.Windowed => "Gra działa w oknie",
        CauseKind.SpansMonitors => monitors > 0 ? $"Jedno okno gry zajmuje {monitors} monitory" : "Jedno okno gry zajmuje kilka monitorów",
        CauseKind.VulkanOrOpenGl => "Gra rysuje przez Vulkan albo OpenGL bez flip model",
        CauseKind.Direct3D9 => "Gra używa DirectX 9",
        CauseKind.WindowedOptimizationsOff => "Optymalizacje gier w oknach nie są włączone",
        CauseKind.WindowedOptimizationsHadNoEffect => "Gra nie przeszła na flip model mimo optymalizacji Windows",
        _ => "Nie widzę okna, które to wymusza",
    };

    protected override string CauseAdvice(CauseKind kind) => kind switch
    {
        CauseKind.MultiplaneOverlayDisabled => "Bez płaszczyzn sprzętowych każde okno nad grą wymusza składanie przez DWM.",
        CauseKind.Windowed => "Ustaw w grze pełny ekran albo okno bez ramek na cały monitor.",
        CauseKind.SpansMonitors => "Żadne wyjście nie może wtedy przejąć całego bufora. Połącz ekrany przez NVIDIA Surround albo AMD Eyefinity.",
        CauseKind.VulkanOrOpenGl => "Panel sterowania NVIDIA > Manage 3D settings > Vulkan/OpenGL present method: wybierz Prefer layered on DXGI Swapchain.",
        CauseKind.Direct3D9 => "W oknie zostaje stary model. Ustaw w grze zwykły pełny ekran.",
        CauseKind.WindowedOptimizationsOff => "Ustawienia Windows > System > Ekran > Grafika: włącz optymalizacje gier w oknach i uruchom grę ponownie.",
        CauseKind.WindowedOptimizationsHadNoEffect => "Ustaw w grze zwykły pełny ekran zamiast okna bez ramek.",
        _ => "Sprawdź w grze tryb wyświetlania i rozdzielczość, potem wyjdź z niej przez Alt+Tab i wróć.",
    };

    public override string NextToTheGame => "Obok gry";

    public override string Accept => "Akceptuję";

    public override string WarnAgain => "Ostrzegaj znowu";

    public override string Describe(OverlayEvidence evidence) => evidence switch
    {
        WindowEvidence window =>
            (window.Title.Length > 0 ? $"okno „{window.Title}” nad grą, " : "okno nad grą, ")
            + (window.CoversGame ? "na całą grę" : $"{window.Width} × {window.Height} px")
            + (window.IsClickThrough ? ", przezroczyste dla myszy" : ""),
        LibraryEvidence { IsProxy: true } library => $"gra ładuje ten plik spoza Windows: {library.Path}",
        LibraryEvidence { IsLeftover: true } library => $"{library.File} jest w procesie gry, ale sama nakładka jest wyłączona",
        LibraryEvidence library => $"{library.File} jest w procesie gry",
        PresenterEvidence presenter => $"rysuje przez GPU, {presenter.FramesPerSecond} klatek/s",
        ProcessEvidence running => $"działa w tle, proces {running.Process}",
        _ => "",
    };

    protected override string ShellWindowAdvice => "To pasek zadań, powiadomienie albo menu Windows. Kliknij w grę, żeby wróciła na wierzch.";

    protected override string UnknownWindowAdvice => "Zamknij ten program albo przenieś jego okno na inny monitor.";

    protected override string ProxyLibraryAdvice => "Tak działają ReShade, Special K i podobne mody. Jeśli to nie Twój mod, usuń ten plik z folderu gry.";

    protected override string UnknownPresenterAdvice => "Zamknij albo zminimalizuj ten program na czas gry. Jeśli ma przełącznik akceleracji sprzętowej, wyłącz ją.";

    public override string? ProductAdvice(string? id) => id switch
    {
        "nvidia-overlay" => "NVIDIA App > Settings > Features: wyłącz NVIDIA Overlay.",
        "nvidia-filters" => "NVIDIA App > Settings > Features: wyłącz Game Filters & Photo Mode.",
        "amd-software" => "AMD ładuje tę bibliotekę do gier także przy wyłączonej nakładce. AMD Software > Settings > Preferences: wyłącz In-Game Overlay.",
        "steam" => "Steam > Ustawienia > W grze: wyłącz nakładkę. Dla jednej gry: Właściwości > Ogólne.",
        "epic" => "Epic Games Launcher > Settings: wyłącz nakładkę w grze.",
        "ubisoft" => "Ubisoft Connect > Ustawienia: wyłącz nakładkę w grze.",
        "ea" => "EA App > Settings > Application: wyłącz In-game overlay.",
        "discord" => "Discord > Ustawienia > Nakładka w grze: wyłącz. Akceleracja sprzętowa jest w Ustawienia > Zaawansowane.",
        "xbox-game-bar" => "Ustawienia Windows > Gry > Game Bar: wyłącz albo odinstaluj Game Bar.",
        "rtss" => "Zamknij RTSS albo dodaj w nim grę i ustaw Application detection level na None.",
        "obs" => "Zamknij OBS albo zmień źródło Game Capture na Display Capture.",
        "overwolf" => "Zamknij Overwolf albo wyłącz jego nakładkę dla tej gry.",
        "medal" => "Zamknij Medal albo wyłącz nakładkę w jego ustawieniach.",
        "nahimic" => "Wyłącz usługę Nahimic Service: ładuje moduł OSD do gier.",
        "capframex" => "Zamknij CapFrameX po pomiarze.",
        "frameview" => "Zamknij FrameView po pomiarze.",
        "presentmon-app" => "Zamknij aplikację PresentMon po pomiarze.",
        "reshade" => "Usuń pliki ReShade z folderu gry, jeśli go nie używasz.",
        "special-k" => "Zamknij Special K albo wyłącz go dla tej gry.",
        "csp" => "To mod do Assetto Corsy, nie nakładka.",
        "lossless-scaling" => "Zamknij Lossless Scaling: rysuje własne okno nad grą.",
        "simhub" => "SimHub > Overlays: zatrzymaj układ, który leży nad grą.",
        "racelab" => "Zamknij RaceLab albo przenieś jego widżety na inny monitor.",
        "tinypedal" => "Zamknij TinyPedal albo przenieś jego widżety na inny monitor.",
        "chrome" => "chrome://settings/system: wyłącz akcelerację grafiki i uruchom Chrome ponownie.",
        "edge" => "edge://settings/system: wyłącz akcelerację grafiki i uruchom Edge ponownie.",
        "brave" => "brave://settings/system: wyłącz akcelerację grafiki i uruchom Brave ponownie.",
        "firefox" => "Ustawienia > Ogólne > Wydajność: wyłącz sprzętowe przyspieszanie.",
        "spotify" => "Spotify > Ustawienia > Zgodność: wyłącz akcelerację sprzętową i uruchom Spotify ponownie.",
        "steam-client" => "Steam > Ustawienia > Interfejs: wyłącz akcelerację GPU w widokach WWW albo zminimalizuj Steam.",
        "league-client" => "Klient League of Legends > Ustawienia > Ogólne: ustaw, żeby klient zamykał się na czas gry.",
        "teams" => "Zamknij Teams na czas gry.",
        "nvidia-app" => "Zamknij okno NVIDIA App na czas gry.",
        "wallpaper-engine" => "Wallpaper Engine > Ustawienia: zatrzymuj odtwarzanie, gdy inna aplikacja jest na pełnym ekranie.",
        "webview" => "Jakiś program osadza przeglądarkę. Zamknij to, czego nie potrzebujesz w tle.",
        _ => null,
    };

    public override string PresentationMode => "Tryb prezentacji";

    public override string FpsNow => "FPS teraz";

    public override string FpsAverage => "FPS średnio";

    public override string FpsAverageHint => "od początku tej sesji";

    public override string Vrr(VrrReading? reading) => reading switch
    {
        null => "nie wiem",
        { IsActive: true } => "aktywny",
        { IsPossible: false } => "niedostępny",
        _ => "nieaktywny",
    };

    public override string Describe(RefreshAssessment refresh) => refresh.Range switch
    {
        RefreshRange.AboveRefreshRate => Format($"więcej niż {refresh.To:0} Hz monitora, poza zakresem VRR"),
        RefreshRange.BelowPulsar => Format($"za mało na Pulsara, działa od {refresh.From:0}"),
        RefreshRange.InsidePulsar => Format($"w zakresie Pulsara, od {refresh.From:0} do {refresh.To:0}"),
        _ => "w zakresie odświeżania monitora",
    };

    public override string LowFpsHint => "średnia z 1% najwolniejszych klatek";

    public override string LowestFpsHint => "średnia z 0,1% najwolniejszych klatek";

    public override string Jitter => "Nierówność";

    public override string JitterHint => "średnia zmiana z klatki na klatkę";

    public override string Latency => "Opóźnienie";

    public override string LatencyHint => "od początku klatki do ekranu";

    public override string Hitches => "Przycięcia";

    public override string HitchesHint(double? longestMs) => longestMs is { } longest
        ? Format($"ponad 2,5 zwykłej klatki, najdłuższe {longest:0} ms")
        : "klatki ponad 2,5 raza dłuższe niż zwykle";

    public override string FrameTime => "Czas klatki, ostatnia minuta";

    public override string FrameTimeHint => "Linia: typowa klatka. Słupki: najdłuższa klatka w każdej połówce sekundy, żółte to przycięcia.";

    public override string FrameTimePoint(FramePulse pulse) => Format($"typowa {pulse.UsualMs:0.0} ms, najdłuższa {pulse.LongestMs:0.0} ms");

    public override string SecondsAgo(int seconds) => $"{seconds} s temu";

    public override string JustNow => "teraz";

    public override string ThisSession => "Ta sesja";

    public override string RouteStraight => "prosto";

    public override string RouteThroughDwm => "przez DWM";

    public override string Describe(Route route) => route switch
    {
        Route.Direct => "prosto na ekran",
        Route.Detour => "przez DWM",
        _ => "gra w tle albo bez pomiaru",
    };

    public override string Describe(SessionEvent entry) => entry.Kind switch
    {
        SessionEventKind.Overlay => entry.Overlay switch
        {
            OverlayKind.WindowAbove => $"{entry.Subject}: okno nad grą",
            OverlayKind.LoadedIntoGame => $"{entry.Subject}: w procesie gry",
            OverlayKind.DrawsOnGpu => $"{entry.Subject}: rysuje przez GPU",
            _ => $"{entry.Subject}: działa w tle",
        },
        SessionEventKind.Detour => $"Klatki idą przez DWM. {CauseTitle(entry.Cause ?? CauseKind.Unknown, entry.Subject, 0)}.",
        SessionEventKind.Recovered => "Znowu prosto na ekran",
        SessionEventKind.NoData => "Pomiar się urwał",
        SessionEventKind.FocusLost => entry.Subject is { } name ? $"Na pierwszym planie: {name}" : "Inne okno na pierwszym planie",
        _ => base.Describe(entry),
    };

    public override string NotAGame(string process) => $"{process} to nie gra";

    public override string NotAGameHint => "Program zniknie z pomiaru. Przywrócisz go, dopisując nazwę do listy gier w opcjach.";

    public override string RecordFrames(int seconds) => $"Nagraj {seconds} s do CSV";

    public override string RecordFramesHint => "Jedna linia na klatkę, w formacie samego PresentMona. Odczytają to arkusze i skrypty zrobione pod PresentMon.";

    public override string StopRecording => "Zatrzymaj nagranie";

    public override string ShowFile => "Pokaż plik";

    public override string Describe(RecordingProgress recording) => recording.Phase switch
    {
        RecordingPhase.Waiting => "Wróć do gry. Nagranie ruszy razem z pomiarem: jeden sygnał to start, dwa to koniec.",
        RecordingPhase.Running => Format($"Nagrywam, {recording.Seconds:0} z {recording.Length:0} s."),
        RecordingPhase.Finished => Format($"Zapisane klatki: {recording.Frames:N0}.") + (recording.Summary is { } summary ? $" {Rates(summary)}, {Evenness(summary)}." : ""),
        RecordingPhase.Failed => $"Nie mogę zapisać pliku. {recording.Problem}",
        _ => "",
    };

    public override string Average(double fps) => Format($"Średnio {fps:0} FPS");

    public override string Evenness(FrameSummary pacing) =>
        Format($"nierówność {pacing.JitterMs:0.00} ms")
        + (pacing.LatencyMs is { } latency ? Format($", opóźnienie {latency:0.0} ms") : "")
        + $", {HitchCount(pacing.Hitches)}";

    protected override string HitchCount(long hitches) => Format($"przycięcia: {hitches:N0}");

    public override string BeforeYouPlay => "Przed grą";

    public override string NothingWatched => "Aktualizacje potrafią znowu włączyć nakładki i akcelerację sprzętową. Zaznacz w Pilnowanych ustawieniach, co ma zostać wyłączone, a FlipGuard powie Ci o tym tutaj.";

    public override string GameInWindow => "Grasz w oknie?";

    public override string GameInWindowHint => "Gry na cały monitor FlipGuard znajduje sam. Inną wskaż raz na liście, a ją zapamięta.";

    public override string ChooseProgram => "Wybierz program";

    public override string MeasureProgram => "Mierz go";

    public override string GameAdded(string process) => $"Zapisane. Wróć do {process}, a pomiar ruszy sam.";

    public override string LastSession => "Ostatnia sesja";

    public override string SettingsIntro => "Te ustawienia mogą kosztować podczas gry. Zaznacz te, które mają zostać wyłączone. Gdy aktualizacja któreś włączy, FlipGuard ostrzeże przed grą. Sam niczego nie zmienia.";

    public override string CheckNow => "Sprawdź teraz";

    public override string SettingName(string id) => id switch
    {
        GuardInspector.Chrome => "Chrome, akceleracja sprzętowa",
        GuardInspector.Edge => "Edge, akceleracja sprzętowa",
        GuardInspector.Brave => "Brave, akceleracja sprzętowa",
        GuardInspector.Spotify => "Spotify, akceleracja sprzętowa",
        GuardInspector.Discord => "Discord, akceleracja sprzętowa",
        GuardInspector.Steam => "Steam, akceleracja widoków WWW",
        GuardInspector.GameDvr => "Game Bar, nagrywanie w tle",
        _ => base.SettingName(id),
    };

    public override string SettingState(string id, GuardReading reading) => reading switch
    {
        GuardReading.Off => id == GuardInspector.GameDvr ? "wyłączone" : "wyłączona",
        GuardReading.OffByPolicy => "wyłączona na stałe polityką",
        GuardReading.On => id == GuardInspector.GameDvr ? "włączone" : "włączona",
        GuardReading.OnByPolicy => "wymuszona polityką",
        GuardReading.ProcessRuns => "włączona, jej proces działa",
        GuardReading.SwitchNotFound => "nie widzę przełącznika w pliku ustawień",
        _ => "nie znaleziono",
    };

    public override string SettingAdvice(string id) => id switch
    {
        GuardInspector.Discord => "Discord > Ustawienia > Zaawansowane: wyłącz akcelerację sprzętową.",
        GuardInspector.Steam => "Steam > Ustawienia > Interfejs: wyłącz akcelerację GPU w widokach WWW.",
        GuardInspector.GameDvr => "Ustawienia Windows > Gry > Przechwytywanie: wyłącz nagrywanie w tle.",
        _ => base.SettingAdvice(id),
    };

    protected override string Policy(string id) => $@"Na stałe: HardwareAccelerationModeEnabled = 0 (DWORD) w HKCU\{GuardInspector.PolicyKeys[id]}.";

    public override string SwitchNotFoundHint => "Jeśli ten program zacznie rysować przez GPU podczas gry, i tak zobaczysz go na liście obok gry.";

    public override string WindowsSwitches => "Przełączniki Windows";

    public override string FactName(SystemFactId id) => id switch
    {
        SystemFactId.WindowedGameOptimizations => "Optymalizacje gier w oknach",
        SystemFactId.VariableRefreshRate => "Zmienna częstotliwość odświeżania",
        SystemFactId.GpuScheduling => "Sprzętowe planowanie GPU (HAGS)",
        _ => base.FactName(id),
    };

    public override string FactValue(SystemFact fact) => fact switch
    {
        { Id: SystemFactId.MultiplaneOverlay, IsOn: false } => "wyłączone w rejestrze",
        { Id: SystemFactId.MultiplaneOverlay } => "bez blokady w rejestrze",
        { IsOn: true } => "włączone",
        { IsOn: false } => "wyłączone",
        _ => "decyduje Windows",
    };

    public override string FactMeaning(SystemFactId id) => id switch
    {
        SystemFactId.MultiplaneOverlay => "Pozwala oknu leżeć nad grą na osobnej płaszczyźnie sprzętowej, bez składania przez DWM.",
        SystemFactId.WindowedGameOptimizations => "Przenosi gry DirectX 10 i 11 w oknie ze starego modelu blt na flip model.",
        SystemFactId.VariableRefreshRate => "Dodaje VRR pełnoekranowym grom DirectX 11, które same go nie obsługują.",
        _ => "Kolejkę GPU obsługuje sama karta zamiast Windows.",
    };

    public override string NoSessionsYet => "Pierwsza sesja zapisze się po wyjściu z gry.";

    public override string RateSessions => "Oznacz, w których sesjach obraz był ostry, a w których zły. Pokażę wtedy, czym się różniły.";

    public override string NoDifference => "Ostre i złe sesje niczym się tu nie różnią. Przyczyna leży poza tym, co mierzy FlipGuard.";

    public override string WithAndWithout => "Z nakładką i bez niej";

    public override string WithAndWithoutHint => "To średnie z Twoich sesji, więc różnią się też same mecze. Im więcej grasz na oba sposoby, tym więcej to mówi.";

    public override string With(SessionNumbers numbers) => $"z nią, {Amount(numbers)}";

    public override string Without(SessionNumbers numbers) => $"bez niej, {Amount(numbers)}";

    public override string StraightShare => "Prosto na ekran";

    public override string VrrShare => "G-SYNC aktywny";

    public override string HitchesPerHour => "Przycięcia na godzinę";

    public override string BadAgainstSharp => "Co różni złe sesje od ostrych";

    public override string BadAgainstSharpHint => "To poszlaka, nie dowód. Im więcej ocenionych sesji, tym pewniejsza.";

    public override string InBad => "w złych";

    public override string InSharp => "w ostrych";

    public override string CountOf(int part, int whole) => $"{part} z {whole}";

    public override string Describe(SessionTrait trait) => trait.Kind switch
    {
        TraitKind.PresentMode => $"tryb: {ModeLabel(Enum.Parse<PresentMode>(trait.Subject))}",
        TraitKind.SomeFramesComposed => "część klatek szła przez DWM",
        TraitKind.WindowAbove => $"{trait.Subject}: okno nad grą",
        TraitKind.LoadedIntoGame => $"{trait.Subject}: w procesie gry",
        TraitKind.DrawsOnGpu => $"{trait.Subject}: rysuje przez GPU",
        TraitKind.RunsInBackground => $"{trait.Subject}: działa w tle",
        TraitKind.SettingOn => $"{SettingName(trait.Subject)}: włączone",
        TraitKind.VrrOn => "G-SYNC aktywny",
        TraitKind.VrrPartlyOff => "G-SYNC nieaktywny przez część sesji",
        TraitKind.InsideRefreshRange => "FPS w zakresie odświeżania",
        TraitKind.OutsideRefreshRange => "FPS poza zakresem odświeżania",
        _ => base.Describe(trait),
    };

    public override string Sharp => "Ostry";

    public override string SharpHint => "Obraz w tej sesji był ostry";

    public override string Bad => "Zły";

    public override string BadHint => "Obraz w tej sesji był zły";

    public override string Copy => "Kopiuj";

    public override string CopyHint => "Kopiuje liczby jako tekst, gotowy do wklejenia w poście";

    public override string Copied => "Skopiowane";

    public override string LogHint => "Otwiera plik ze wszystkimi liczbami z tej gry";

    public override string OpenFolder => "Otwórz logi gier";

    public override string OpenFolderHint => "Czytelny plik z każdej gry i jedna tabela ze wszystkimi, gotowa do Excela";

    public override string NoOverlays => "bez nakładek";

    public override string Straight(double share) => $"{Percent(share)} prosto";

    public override string Summary(SessionRecord session, string version)
    {
        string vrr = session.VrrShare is { } share ? $", G-SYNC aktywny przez {Percent(share)}" : "";
        string numbers = session.Pacing is { } pacing ? $"{Rates(pacing)}\n{Evenness(pacing)}" : Average(session.AverageFps);
        string screen = session.Display is { } display ? Format($"{display.Name}, {display.Width} × {display.Height}, {display.RefreshHz:0} Hz\n") : "";
        return Format($"{session.Game}, {Length(session.MeasuredSeconds)}, {session.StartedAt.ToLocalTime():d MMM yyyy}\n")
            + screen
            + $"{ModeLabel(session.MainMode)}, {Percent(session.DirectShare)} prosto na ekran{vrr}\n"
            + $"{numbers}\n"
            + $"Obok gry: {OverlayNames(session)}\n"
            + $"Zmierzone przez FlipGuard {version}";
    }

    public override string LogPeriod(DateTimeOffset start, DateTimeOffset end, double measuredSeconds) =>
        Format($"{start:d MMMM yyyy}, od {start:HH:mm} do {end:HH:mm}, zmierzone {Length(measuredSeconds)}");

    public override string LogAverage => "Średnio";

    public override string LogNotMeasured => "FlipGuard 1.0 nie zapisywał 1% low, 0.1% low, nierówności ani opóźnienia.";

    public override string LogFrames => "Klatki";

    public override string LogLongest => "Najdłuższa klatka";

    public override string LogWay => "Droga na ekran";

    public override string LogMode => "Tryb";

    public override string LogInsideRange => "FPS w zakresie odświeżania";

    public override string LogMonitor => "Monitor";

    public override string LogRating => "Obraz";

    public override string LogShare(double share) => $"{Percent(share)} czasu";

    public override string LogHappened => "Przebieg";

    public override string LogMinutes => "Minuta po minucie";

    public override string LogTime => "Godzina";

    public override IReadOnlyList<string> TableColumns { get; } =
    [
        "Data", "Godzina", "Gra", "Minuty", "FPS średnio", "1% low", "0.1% low", "Najdłuższa klatka (ms)", "Nierówność (ms)", "Opóźnienie (ms)", "Przycięcia",
        "Tryb", "Prosto na ekran (%)", "G-SYNC aktywny (%)", "Obok gry", "Monitor", "Rozdzielczość", "Hz", "Obraz",
    ];

    public override string SensorFrames => "Klatki";

    public override string SensorLibraries => "Biblioteki w grze";

    public override string SensorCost => "Koszt pomiaru";

    public override string Cost(double? percent) => percent is { } value ? Format($"{value:0.0}% procesora") : "liczę";

    public override string Describe(SensorStatus status) => status.Note switch
    {
        SensorNote.Off => "Czeka na grę.",
        SensorNote.Starting => "Uruchamia się.",
        SensorNote.MeasuringFrames => $"{status.Detail} mierzy klatki.",
        SensorNote.WatchingLibraries => "Widzi każdą bibliotekę ładowaną do gier.",
        SensorNote.ReadingVrr => "Sterownik NVIDIA podaje stan G-SYNC.",
        SensorNote.Simulated => "Tryb demo, dane symulowane.",
        SensorNote.NeedsAdministrator => "Potrzebne są uprawnienia administratora. Uruchom FlipGuard jako administrator.",
        SensorNote.ToolMissing => $"Brakuje programu {status.Detail}. Pobierz go poniżej.",
        SensorNote.ToolModified => $"{status.Detail} to nie jest oficjalny plik, więc go nie uruchamiam. Usuń go i pobierz ponownie.",
        SensorNote.ToolStopped => $"PresentMon zakończył pracę. {status.Detail}",
        SensorNote.SessionStopped => "Inny program zatrzymał sesję ETW. Uruchom FlipGuard ponownie.",
        SensorNote.NoNvidiaDriver => "Nie ma sterownika NVIDIA, więc nie wiem, czy VRR działa.",
        SensorNote.DriverTooOld => "Sterownik NVIDIA jest za stary, żeby podać stan G-SYNC.",
        SensorNote.DriverRefused => $"Sterownik NVIDIA nie odpowiedział. {status.Detail}",
        _ => $"Nie działa: {status.Detail}",
    };

    public override string Options => "Opcje";

    public override string SoundOnDetour => "Dźwięk, gdy klatki zaczną iść przez DWM";

    public override string SoundOnCaution => "Dźwięk, gdy obok gry pojawi się nakładka";

    public override string Play => "Posłuchaj";

    public override string StartWithWindows => "Uruchamiaj razem z Windows, w zasobniku i bez pytania UAC";

    public override string HasPulsar => "Mój monitor ma G-SYNC Pulsar";

    public override string PulsarLowFpsHint => "Ta sama liczba co Pulsar Low FPS w menu monitora, fabrycznie 90. Przy tylu klatkach i mniej Pulsar się wyłącza.";

    public override string Language => "Język";

    public override string LanguageOfWindows => "Taki jak Windows";

    public override string WindowedGames => "Gry działające w oknie";

    public override string WindowedGamesHint => "Nazwy procesów po przecinku. Otwarty program możesz też wskazać na pierwszej stronie, gdy nie działa żadna gra.";

    public override string SaveList => "Zapisz listę";

    public override string SaveReport => "Zapisz raport diagnostyczny";

    public override string ProjectPage => "Kod źródłowy i pomoc";

    public override string Download(string? tool) => $"Pobierz {tool} z GitHuba Intela";

    public override string DownloadHint => "Niecały megabajt, oficjalne wydanie. Zanim go uruchomię, porównam sumę SHA-256 z tą, którą podaje GitHub.";

    public override string Downloading => "Pobieram i sprawdzam sumę SHA-256.";

    public override string Downloaded => "PresentMon jest gotowy.";

    public override string DownloadFailed(string problem) => $"Nie udało się pobrać PresentMon. {problem}";

    public override string ReportSaved(string path) => $"Raport zapisany: {path}";

    public override string ReportFailed(string problem) => $"Nie mogę zapisać raportu. {problem}";

    public override string ListSaved => "Lista gier zapisana.";

    public override string AutostartOn => "FlipGuard wystartuje przy logowaniu z kopii w Program Files.";

    public override string AutostartOff => "FlipGuard nie będzie startował z Windows.";

    public override string AutostartFailed(string problem) => $"Nie mogę zmienić autostartu. {problem}";

    public override string AutostartUpdated(string version) => $"Kopia, która startuje z Windows, też ma już wersję {version}.";
}
