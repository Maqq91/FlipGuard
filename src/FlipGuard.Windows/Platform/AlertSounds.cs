using FlipGuard.Core.Engine;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;

namespace FlipGuard.Windows.Platform;

/// <summary>
/// Signals changes by sound only. A toast or a popup would itself be a window above the game and could cause the very
/// detour it reports.
/// </summary>
public sealed unsafe class AlertSounds
{
    private const int SampleRate = 48_000;

    // Pinned: PlaySound reads the memory asynchronously, long after the call returned.
    private readonly Dictionary<AlertKind, byte[]> _sounds = new()
    {
        [AlertKind.Detour] = BuildWave(660, 440),
        [AlertKind.Caution] = BuildWave(550),
        [AlertKind.Recovered] = BuildWave(440, 660),
        [AlertKind.RecordingStarted] = BuildWave(990),
        [AlertKind.RecordingEnded] = BuildWave(990, 990),
    };

    public void Play(AlertKind kind)
    {
        byte[] wave = _sounds[kind];
        fixed (byte* data = wave)
        {
            PInvoke.PlaySound(new PCWSTR((char*)data), HMODULE.Null, SND_FLAGS.SND_MEMORY | SND_FLAGS.SND_ASYNC | SND_FLAGS.SND_NODEFAULT);
        }
    }

    /// <summary>16-bit mono WAV with one soft tone per frequency. The fades avoid clicks.</summary>
    internal static byte[] BuildWave(params ReadOnlySpan<int> frequencies)
    {
        const double ToneSeconds = 0.16, FadeSeconds = 0.02, Volume = 0.22;
        int toneSamples = (int)(SampleRate * ToneSeconds);
        int dataBytes = toneSamples * frequencies.Length * sizeof(short);
        byte[] wave = GC.AllocateArray<byte>(44 + dataBytes, pinned: true);

        using var writer = new BinaryWriter(new MemoryStream(wave));
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        foreach (int frequency in frequencies)
        {
            for (int i = 0; i < toneSamples; i++)
            {
                double t = (double)i / SampleRate;
                double fade = Math.Min(1, Math.Min(t, ToneSeconds - t) / FadeSeconds);
                writer.Write((short)(short.MaxValue * Volume * fade * Math.Sin(2 * Math.PI * frequency * t)));
            }
        }

        return wave;
    }
}
