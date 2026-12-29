using KokoroSharp.Core;
using KokoroSharp.Processing;
using Whisper.net;

namespace Hush;

internal sealed class WhisperModel(string path) : IDisposable
{
    public const string FileName = "ggml-large-v3-turbo.bin";
    public const int SampleRate = 16_000;

    private readonly WhisperFactory factory = WhisperFactory.FromPath(path);

    public async Task<IReadOnlyList<SpeechSegment>> TranscribeAsync(
        float[] samples, bool timedWords, CancellationToken cancellationToken)
    {
        var builder = factory.CreateBuilder().WithLanguage("auto").WithNoContext();
        if (timedWords)
        {
            builder.WithTokenTimestamps().WithMaxSegmentLength(1).SplitOnWord();
        }

        await using var processor = builder.Build();
        var result = new List<SpeechSegment>();
        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
        {
            if (!string.IsNullOrWhiteSpace(segment.Text))
            {
                result.Add(new SpeechSegment(segment.Start, segment.End, segment.Text));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    public void Dispose() => factory.Dispose();
}

internal readonly record struct SpeechSegment(TimeSpan Start, TimeSpan End, string Text);

internal sealed class VoiceModel : IDisposable
{
    public const string FileName = "kokoro-v1.0.onnx";
    public const int SampleRate = 24_000;

    private readonly KokoroModel model;
    private readonly KokoroVoice voice;

    public VoiceModel(string path)
    {
        voice = KokoroVoice.FromPath(Path.Combine(AppContext.BaseDirectory, "voices", "af_heart.npy"));
        model = new KokoroModel(path);
    }

    public IEnumerable<float[]> Synthesize(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tokens = Tokenizer.Tokenize(text);
        foreach (var segment in SegmentationSystem.SplitToSegments(tokens, new()))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = model.Infer(segment, voice.Features);
            cancellationToken.ThrowIfCancellationRequested();
            if (samples.Length > 0)
            {
                yield return samples;
            }
        }
    }

    public void Dispose() => model.Dispose();
}
