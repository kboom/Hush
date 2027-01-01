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
