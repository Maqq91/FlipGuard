using System.Reflection;
using FlipGuard.App.Localization;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Tests;

public sealed class TextsTests
{
    public static TheoryData<string> Languages => ["English", "Polish"];

    private static Texts Of(string language) => For(Enum.Parse<UiLanguage>(language));

    private static Texts For(UiLanguage language) => Texts.For(language);

    /// <summary>Names of products, switches and units that read the same in both languages.</summary>
    private static readonly string[] SameInPolish = ["LowFps", "LowestFps", "ContrastTitle", "Log", "LogFps", "LogMonitor"];

    [Fact]
    public void Polish_translates_everything()
    {
        var missing = typeof(Texts)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.IsVirtual && !method.IsFinal)
            .Where(method => typeof(PolishTexts).GetMethod(
                method.Name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                method.GetParameters().Select(parameter => parameter.ParameterType).ToArray())!.DeclaringType != typeof(PolishTexts))
            .Select(method => method.Name.Replace("get_", "", StringComparison.Ordinal))
            .Except(SameInPolish);
        Assert.Empty(missing);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_verdict_mode_and_cause_has_its_sentence(string language)
    {
        var text = Of(language);
        foreach (var reason in Enum.GetValues<VerdictReason>())
        {
            foreach (var mode in Enum.GetValues<PresentMode>())
            {
                var verdict = new Verdict(VerdictLevel.Detour, reason)
                {
                    Mode = mode,
                    DirtyShare = 0.12,
                    MissingTool = "PresentMon",
                    Settings = [GuardInspector.Chrome],
                    Overlays = [Make.Overlay(), Make.Overlay(OverlayKind.DrawsOnGpu, "Chrome")],
                    Sensor = SensorStatus.Failed(SensorNote.NoNvidiaDriver),
                };
                AssertSentence(text.Headline(verdict));
                AssertSentence(text.Detail(verdict));
            }
        }

        foreach (var kind in Enum.GetValues<CauseKind>())
        {
            AssertSentence(text.CauseTitle(kind, "Discord", 2));
            AssertSentence(text.CauseAdvice(new Cause(kind, Make.Overlay())));
        }

        foreach (var note in Enum.GetValues<SensorNote>())
        {
            AssertSentence(text.Describe(new SensorStatus(SensorState.Failed, note, "detail")));
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_known_program_and_setting_comes_with_advice(string language)
    {
        var text = Of(language);
        Assert.Empty(OverlayCatalog.Products.Where(product => string.IsNullOrEmpty(text.ProductAdvice(product.Id))).Select(product => product.Id));

        foreach (var setting in new GuardInspector(new FakeProbe()).Inspect(new HashSet<string>()))
        {
            Assert.NotEqual(setting.Id, text.SettingName(setting.Id));
            AssertSentence(text.SettingAdvice(setting.Id));
            foreach (var reading in Enum.GetValues<GuardReading>())
            {
                AssertSentence(text.SettingState(setting.Id, reading));
            }
        }

        foreach (var id in Enum.GetValues<SystemFactId>())
        {
            AssertSentence(text.FactName(id));
            AssertSentence(text.FactMeaning(id));
            AssertSentence(text.FactValue(new SystemFact(id, null)));
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_trait_and_event_can_be_told(string language)
    {
        var text = Of(language);
        foreach (var kind in Enum.GetValues<TraitKind>())
        {
            AssertSentence(text.Describe(new SessionTrait(kind, kind == TraitKind.PresentMode ? nameof(PresentMode.ComposedFlip) : "Chrome")));
        }

        foreach (var kind in Enum.GetValues<SessionEventKind>())
        {
            AssertSentence(text.Describe(new SessionEvent(1, kind, "Chrome", OverlayKind.Running, CauseKind.WindowAbove, "old text")));
        }

        foreach (var phase in Enum.GetValues<RecordingPhase>().Except([RecordingPhase.Idle]))
        {
            AssertSentence(text.Describe(RecordingProgress.None with { Phase = phase, Frames = 21_034, Summary = new FrameSummary(350, 291, 214, 0.21, 1.7, 1, 24) }));
        }
    }

    [Fact]
    public void Summary_is_ready_to_paste()
    {
        var session = SessionStoreTests.Session("20261231T200000000Z") with
        {
            Game = "Nightlap",
            StartedAt = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero),
            MeasuredSeconds = 986,
            AverageFps = 349.8,
            VrrShare = 0.9997,
            Pacing = new FrameSummary(349.8, 291.4, 214.2, 0.214, 1.68, 3, 24.1),
            Overlays = [new SessionOverlay("module:nvidia-overlay", "NVIDIA Overlay", OverlayKind.LoadedIntoGame, 900)],
        };
        Assert.Equal(
            """
            Nightlap, 16 min, 31 Dec 2026
            XB273U F5, 2560 × 1440, 360 Hz
            Independent Flip, 100% straight to the screen, G-SYNC on for 99.9%
            350 FPS on average, 1% low 291, 0.1% low 214
            jitter 0.21 ms, latency 1.7 ms, 3 hitches
            Next to the game: NVIDIA Overlay
            Measured with FlipGuard 9.9.9
            """.ReplaceLineEndings("\n"),
            Texts.English.Summary(session, "9.9.9"));
        Assert.Contains(
            "Średnio 350 FPS, 1% low 291, 0.1% low 214\nnierówność 0,21 ms, opóźnienie 1,7 ms, przycięcia: 3\n",
            Texts.Polish.Summary(session, "9.9.9"),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(45, "45 s")]
    [InlineData(986, "16 min")]
    [InlineData(3900, "1 h 05 min")]
    public void Lengths_are_short(double seconds, string expected) => Assert.Equal(expected, Texts.Length(seconds));

    /// <summary>Catches forgotten cases and placeholders that were never filled.</summary>
    private static void AssertSentence(string sentence)
    {
        Assert.False(string.IsNullOrWhiteSpace(sentence));
        Assert.DoesNotContain("  ", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("{", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("..", sentence, StringComparison.Ordinal);
    }
}
