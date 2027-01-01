using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using NAudio;
using NAudio.Wave;

namespace Hush;

internal sealed class SpeechAudio(string modelDirectory)
{
    private const int PreviewInterval = (int)(WhisperModel.SampleRate * 0.65);
    private const int PreviewWindow = WhisperModel.SampleRate * 10;

    private readonly Lazy<WhisperModel> whisper = new(() => new(Path.Combine(modelDirectory, WhisperModel.FileName)));

    public bool CanDictate => File.Exists(Path.Combine(modelDirectory, WhisperModel.FileName));

    public Task<string> RecordAsync(CancellationToken stop, CancellationToken cancel, IProgress<RecordingUpdate> progress) =>
        Task.Run(() => CaptureAsync(stop, cancel, progress), cancel);

    private async Task<string> CaptureAsync(
        CancellationToken stop, CancellationToken cancel, IProgress<RecordingUpdate> progress)
    {
        cancel.ThrowIfCancellationRequested();
        if (stop.IsCancellationRequested)
        {
            return "";
        }

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var recording = CancellationTokenSource.CreateLinkedTokenSource(stop, cancel, limit.Token);
        using var input = new WaveInEvent
        {
            DeviceNumber = -1,
            BufferMilliseconds = 100,
            WaveFormat = new WaveFormat(WhisperModel.SampleRate, 16, 1)
        };
        var chunks = Channel.CreateBounded<float[]>(80);
        input.DataAvailable += (_, data) =>
        {
            var values = MemoryMarshal.Cast<byte, short>(data.Buffer.AsSpan(0, data.BytesRecorded));
            var block = new float[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                block[i] = values[i] / 32768f;
            }
            if (!chunks.Writer.TryWrite(block))
            {
                chunks.Writer.TryComplete(new IOException("Audio input fell behind."));
            }
        };
        input.RecordingStopped += (_, result) => chunks.Writer.TryComplete(result.Exception);
        var audio = new List<float>();
        var transcript = new PreviewTranscript();
        var lastPreview = 0;
        Task preview = Task.CompletedTask;
        var started = false;

        try
        {
            try
            {
                recording.Token.ThrowIfCancellationRequested();
                input.StartRecording();
                started = true;
                await foreach (var block in chunks.Reader.ReadAllAsync(recording.Token))
                {
                    audio.AddRange(block);
                    recording.Token.ThrowIfCancellationRequested();
                    if (audio.Count - lastPreview >= PreviewInterval && preview.IsCompleted)
                    {
                        await preview;
                        lastPreview = audio.Count;
                        var start = Math.Max(0, audio.Count - PreviewWindow);
                        var window = audio.GetRange(start, audio.Count - start).ToArray();
                        preview = Task.Run(() => UpdatePreviewAsync(window, start, transcript, progress, recording.Token));
                    }
                }
                if (!recording.IsCancellationRequested)
                {
                    throw new IOException("The audio input stopped unexpectedly.");
                }
            }
            catch (OperationCanceledException) when (recording.IsCancellationRequested) { }
            finally
            {
                if (started)
                {
                    input.StopRecording();
                }
            }

            cancel.ThrowIfCancellationRequested();
            if (!started)
            {
                return "";
            }
            progress.Report(new("", Finishing: true));
            using var drainLimit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            drainLimit.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                await foreach (var block in chunks.Reader.ReadAllAsync(drainLimit.Token))
                {
                    audio.AddRange(block);
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new IOException("The audio input did not finish stopping.");
            }
        }
        finally
        {
            await preview;
        }

        cancel.ThrowIfCancellationRequested();
        if (!audio.Exists(sample => Math.Abs(sample) > 160f / 32768))
        {
            return "";
        }
        var final = await whisper.Value.TranscribeAsync(audio.ToArray(), timedWords: false, cancel);
        return string.Concat(final.Select(segment => segment.Text));
    }

    private async Task UpdatePreviewAsync(float[] window, int start, PreviewTranscript transcript,
        IProgress<RecordingUpdate> progress, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var words = await whisper.Value.TranscribeAsync(window, timedWords: true, cancellationToken);
            if (!cancellationToken.IsCancellationRequested && transcript.Update(words, start, start + window.Length) is { } text)
            {
                progress.Report(new(text));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception error) when (IsDeviceOrModelError(error))
        {
            Trace.TraceWarning("Hush preview failed: {0}", error.GetType().Name);
        }
    }

    internal static bool IsDeviceOrModelError(Exception error) => error is IOException or Win32Exception
        or MmException or DllNotFoundException or InvalidOperationException
        or BadImageFormatException or TimeoutException or Whisper.net.WhisperModelLoadException;
}

internal sealed class PreviewTranscript
{
    private const int Revise = WhisperModel.SampleRate * 7;

    private readonly StringBuilder prefix = new();
    private int boundary = -1;
    private string text = "";
    private bool heldRegression;

    public string? Update(IReadOnlyList<SpeechSegment> words, int start, int end)
    {
        var fresh = words.Select(word => (
            Offset: start + (int)Math.Round((word.Start.TotalSeconds + word.End.TotalSeconds) * WhisperModel.SampleRate / 2),
            word.Text)).Where(word => word.Offset > boundary).ToArray();
        if (fresh.Length == 0)
        {
            return null;
        }

        var candidate = (prefix.ToString() + string.Concat(fresh.Select(word => word.Text))).Trim();
        if (candidate.Length < text.Length * 0.72 && !heldRegression)
        {
            heldRegression = true;
            return null;
        }
        heldRegression = false;
        text = candidate;
        var stableUntil = end - Revise;
        foreach (var word in fresh.Where(word => word.Offset <= stableUntil))
        {
            prefix.Append(word.Text);
            boundary = stableUntil;
        }
        return text;
    }
}
