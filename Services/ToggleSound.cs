using System.IO;
using System.Media;

namespace Blanker.Services;

internal static class ToggleSound
{
    private static readonly object Gate = new();
    private static SoundPlayer? _player;
    private static MemoryStream? _stream;

    public static void Play(bool enabled)
    {
        // Two-tone: C → higher G (on), C → lower G (off).
        const double c5 = 523.25;
        const double g5 = 783.99; // fifth above C
        const double g4 = 392.00; // fifth below C
        var wav = BuildTwoToneWav(c5, enabled ? g5 : g4, noteMs: 85, gapMs: 18, peak: 0.2);

        lock (Gate)
        {
            try
            {
                // Stop any in-flight blip so a new hotkey press plays immediately.
                _player?.Stop();
                _player?.Dispose();
                _stream?.Dispose();

                _stream = new MemoryStream(wav);
                _player = new SoundPlayer(_stream);
                _player.Load();
                _player.Play();
            }
            catch
            {
                // ignore audio failures
            }
        }
    }

    private static byte[] BuildTwoToneWav(
        double freq1,
        double freq2,
        int noteMs,
        int gapMs,
        double peak)
    {
        const int sampleRate = 22050;
        var noteSamples = sampleRate * noteMs / 1000;
        var gapSamples = sampleRate * gapMs / 1000;
        var sampleCount = noteSamples * 2 + gapSamples;
        var dataSize = sampleCount * 2;
        var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream);

        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        WriteNote(writer, sampleRate, noteSamples, freq1, peak);
        WriteSilence(writer, gapSamples);
        WriteNote(writer, sampleRate, noteSamples, freq2, peak);

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteSilence(BinaryWriter writer, int samples)
    {
        for (var i = 0; i < samples; i++)
            writer.Write((short)0);
    }

    private static void WriteNote(BinaryWriter writer, int sampleRate, int sampleCount, double frequencyHz, double peak)
    {
        var attack = Math.Max(1, (int)(sampleRate * 0.01));
        var release = Math.Max(1, (int)(sampleRate * 0.04));

        for (var i = 0; i < sampleCount; i++)
        {
            var t = i / (double)sampleRate;
            var envelope = 1.0;
            if (i < attack)
                envelope = i / (double)attack;
            else if (i > sampleCount - release)
                envelope = Math.Max(0, (sampleCount - i) / (double)release);

            var sample =
                Math.Sin(2 * Math.PI * frequencyHz * t) * 0.82 +
                Math.Sin(4 * Math.PI * frequencyHz * t) * 0.18;

            writer.Write((short)(sample * envelope * peak * short.MaxValue));
        }
    }
}
