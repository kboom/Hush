using System.Diagnostics;
using NAudio.Wave;
using Whisper.net.LibraryLoader;

namespace Hush;

internal static class SpeechCheck
{
    public static async Task<int> RunAsync(string modelPath, string wavePath, string expectedPhrase)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var source = new WaveFileReader(wavePath);
        if (source.WaveFormat.Encoding != WaveFormatEncoding.Pcm || source.WaveFormat.BitsPerSample != 16 ||
            source.WaveFormat.SampleRate != WhisperModel.SampleRate || source.WaveFormat.Channels != 1 ||
            source.TotalTime < TimeSpan.FromSeconds(1) || source.TotalTime > TimeSpan.FromSeconds(30))
        {
            throw new InvalidOperationException("Supply a mono 16 kHz, 16-bit PCM WAV file between 1 and 30 seconds long.");
        }

        var reader = source.ToSampleProvider();
        var samples = new List<float>();
        var buffer = new float[WhisperModel.SampleRate];
        while (reader.Read(buffer, 0, buffer.Length) is var count && count != 0)
        {
            samples.AddRange(buffer.AsSpan(0, count));
        }

        if (samples.Count < WhisperModel.SampleRate || !samples.Any(sample => Math.Abs(sample) > 0.01))
        {
            throw new InvalidOperationException("The WAV file contains insufficient usable audio.");
        }

        using var whisper = new WhisperModel(modelPath);
        var audio = samples.ToArray();
        var elapsed = Stopwatch.StartNew();
        var preview = await whisper.TranscribeAsync(audio, timedWords: true, timeout.Token);
        var firstPreview = elapsed.Elapsed;
        var final = await whisper.TranscribeAsync(audio, timedWords: false, timeout.Token);
        if (preview.Count(segment => segment.End > segment.Start) < 2 ||
            !string.Concat(preview.Select(segment => segment.Text)).Contains(expectedPhrase, StringComparison.OrdinalIgnoreCase) ||
            !string.Concat(final.Select(segment => segment.Text)).Contains(expectedPhrase, StringComparison.OrdinalIgnoreCase) ||
            RuntimeOptions.LoadedLibrary != RuntimeLibrary.Cuda12)
        {
            throw new InvalidOperationException("CUDA dictation did not return timed preview words and the expected final phrase.");
        }

        Console.WriteLine($"Whisper CUDA 12: {preview.Count} timed preview segments in {firstPreview.TotalMilliseconds:F0} ms; final phrase matched.");
        return 0;
    }
}
