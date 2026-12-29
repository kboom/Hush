using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Whisper.net.LibraryLoader;

namespace Hush;

internal static class SpeechCheck
{
    public static async Task<int> RunAsync(string whisperPath, string voicePath)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        const string phrase = "Can you check the current time? This is a local Hush voice test. Read it aloud when you are ready.";
        var elapsed = Stopwatch.StartNew();
        using var voice = new VoiceModel(voicePath);
        var voiceLoad = elapsed.Elapsed;
        elapsed.Restart();
        using var chunks = voice.Synthesize(phrase, timeout.Token).GetEnumerator();
        if (!chunks.MoveNext())
        {
            throw new InvalidOperationException("Kokoro produced no audio.");
        }

        var firstAudio = elapsed.Elapsed;
        var speech = new List<float>(chunks.Current);
        while (chunks.MoveNext())
        {
            speech.AddRange(chunks.Current);
        }

        using var bytes = new MemoryStream(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(speech)).ToArray());
        using var source = new RawSourceWaveStream(bytes, WaveFormat.CreateIeeeFloatWaveFormat(VoiceModel.SampleRate, 1));
        var resampler = new WdlResamplingSampleProvider(source.ToSampleProvider(), WhisperModel.SampleRate);
        var samples = new List<float>();
        var buffer = new float[WhisperModel.SampleRate];
        while (resampler.Read(buffer, 0, buffer.Length) is var count && count != 0)
        {
            samples.AddRange(buffer.AsSpan(0, count));
        }

        if (samples.Count < WhisperModel.SampleRate || !samples.Any(sample => Math.Abs(sample) > 0.01))
        {
            throw new InvalidOperationException("Kokoro produced insufficient usable audio.");
        }

        using var whisper = new WhisperModel(whisperPath);
        var audio = samples.ToArray();
        elapsed.Restart();
        var preview = await whisper.TranscribeAsync(audio, timedWords: true, timeout.Token);
        var firstPreview = elapsed.Elapsed;
        var final = await whisper.TranscribeAsync(audio, timedWords: false, timeout.Token);
        if (preview.Count(segment => segment.End > segment.Start) < 2 ||
            !string.Concat(preview.Select(segment => segment.Text)).Contains("current time", StringComparison.OrdinalIgnoreCase) ||
            !string.Concat(final.Select(segment => segment.Text)).Contains("current time", StringComparison.OrdinalIgnoreCase) ||
            RuntimeOptions.LoadedLibrary != RuntimeLibrary.Cuda12)
        {
            throw new InvalidOperationException("CUDA dictation did not return timed preview words and the expected final phrase.");
        }

        Console.WriteLine($"Kokoro CPU: load {voiceLoad.TotalMilliseconds:F0} ms, first audio {firstAudio.TotalMilliseconds:F0} ms.");
        Console.WriteLine($"Whisper CUDA 12: {preview.Count} timed preview segments in {firstPreview.TotalMilliseconds:F0} ms; final phrase matched.");
        return 0;
    }
}
