using System.ComponentModel;
using System.Diagnostics;

namespace Hush;

internal enum Icon { Mic, Listening, Working, Speaking, Copied, Retry }

internal sealed record Overlay(Icon Icon = Icon.Mic, string Title = "", string Body = "",
    string Hint = "", int ClearAfterMs = 0);

internal readonly record struct RecordingUpdate(string Text, bool Finishing = false);

internal delegate Task<string> RecordSpeech(
    CancellationToken stop, CancellationToken cancel, IProgress<RecordingUpdate> progress);
internal delegate Task SpeakSpeech(string text, CancellationToken cancel, Action started);

internal sealed class Interaction(
    RecordSpeech? record,
    Func<nint, CancellationToken, Task<string>> select,
    Func<string> readClipboard,
    SpeakSpeech? speak,
    Action<string> copy)
{
    private Turn? turn;
    private string? pendingText;

    public Overlay View { get; private set; } = new();
    public bool CanDiscard => pendingText is not null;
    public bool IsReading => turn is { Recording: false };
    public event Action<Overlay>? Changed;

    public async Task ToggleDictationAsync()
    {
        if (turn is { Recording: true } active)
        {
            ShowFinishing();
            active.Stop.Cancel();
            return;
        }
        if (IsReading)
        {
            StopReading();
            return;
        }
        if (pendingText is not null)
        {
            CopyPending();
            return;
        }
        if (record is null)
        {
            Notice("Local dictation is not set up", "See the Hush setup instructions");
            return;
        }

        using var current = new Turn(true);
        turn = current;
        ShowListening("Waiting for speech...");
        var progress = new Progress<RecordingUpdate>(update =>
        {
            if (turn != current)
            {
                return;
            }
            if (update.Finishing)
            {
                ShowFinishing();
            }
            else if (!current.Stop.IsCancellationRequested)
            {
                ShowListening(update.Text);
            }
        });

        try
        {
            var text = (await record(current.Stop.Token, current.Cancel.Token, progress)).Trim();
            if (turn == current)
            {
                Finish(current);
                if (text.Length == 0)
                {
                    Notice("No speech to copy", "Clipboard unchanged");
                }
                else
                {
                    pendingText = text;
                    CopyPending();
                }
            }
        }
        catch (OperationCanceledException) when (current.Cancel.IsCancellationRequested) { }
        catch (Exception error) when (SpeechAudio.IsDeviceOrModelError(error))
        {
            Failure(current, "Microphone or local recognition unavailable", error);
        }
        finally
        {
            Finish(current);
        }
    }

    public async Task ReadAsync(nint target = default, bool fromClipboard = false)
    {
        if (IsReading)
        {
            StopReading();
            return;
        }
        if (turn is not null || pendingText is not null)
        {
            return;
        }
        if (speak is null)
        {
            Notice("Local Read Aloud is not set up", "See the Hush setup instructions");
            return;
        }

        using var current = new Turn(false);
        turn = current;
        Show(new(Icon.Speaking, "Preparing to read", Hint: "Click to stop"));
        try
        {
            var text = SelectedText.Normalize(fromClipboard ? readClipboard() : await select(target, current.Cancel.Token));
            current.Cancel.Token.ThrowIfCancellationRequested();
            if (!text.EnumerateRunes().Any(System.Text.Rune.IsLetterOrDigit))
            {
                Notice(fromClipboard ? "No text on clipboard" : "No readable selection",
                    fromClipboard ? "Copy some text and try again" : "Select text, or copy it and use Read clipboard");
                return;
            }

            IProgress<Overlay> playback = new Progress<Overlay>(view =>
            {
                if (turn == current && !current.Cancel.IsCancellationRequested)
                {
                    Show(view);
                }
            });
            await speak(text, current.Cancel.Token, () =>
                playback.Report(new(Icon.Speaking, "Reading aloud", Hint: "Click or press Ctrl+Alt+R to stop")));
            current.Cancel.Token.ThrowIfCancellationRequested();
            if (turn == current)
            {
                Show(new());
            }
        }
        catch (OperationCanceledException) when (current.Cancel.IsCancellationRequested)
        {
            if (turn == current)
            {
                Notice("Stopped");
            }
        }
        catch (Exception error) when (SpeechAudio.IsDeviceOrModelError(error))
        {
            Failure(current, "Could not read the text", error);
        }
        finally
        {
            Finish(current);
        }
    }

    public void StopReading()
    {
        if (turn is { Recording: false } active)
        {
            Show(new(Icon.Working, "Stopping"));
            active.Cancel.Cancel();
        }
    }

    public void Discard()
    {
        if (turn is null)
        {
            pendingText = null;
            Clear();
        }
    }

    public void Clear()
    {
        if (turn is null && pendingText is null)
        {
            Show(new());
        }
    }

    public void Close()
    {
        var current = turn;
        turn = null;
        pendingText = null;
        current?.Cancel.Cancel();
        current?.Stop.Cancel();
    }

    public void Notice(string title, string hint = "") => Show(new(Icon.Mic, title, Hint: hint, ClearAfterMs: 3000));

    private void CopyPending()
    {
        if (pendingText is not { } text)
        {
            return;
        }
        try
        {
            copy(text);
            pendingText = null;
            Show(new(Icon.Copied, "Copied", Hint: "Paste wherever you want it", ClearAfterMs: 1250));
        }
        catch (Win32Exception)
        {
            Show(new(Icon.Retry, "Clipboard unavailable", text, "Click to retry. Transcript kept."));
        }
    }

    private void ShowListening(string text) => Show(new(Icon.Listening, "Listening", text, "Click to stop and copy"));

    private void ShowFinishing() =>
        Show(new(Icon.Working, "Finishing locally", View.Body, "The final text will be copied automatically"));

    private void Finish(Turn current)
    {
        if (turn == current)
        {
            turn = null;
        }
    }

    private void Failure(Turn current, string hint, Exception error)
    {
        Trace.TraceWarning("Hush interaction failed: {0}", error.GetType().Name);
        if (turn == current)
        {
            Notice("Hush could not finish", hint);
        }
    }

    private void Show(Overlay view)
    {
        View = view;
        Changed?.Invoke(view);
    }

    private sealed class Turn(bool recording) : IDisposable
    {
        public bool Recording { get; } = recording;
        public CancellationTokenSource Stop { get; } = new();
        public CancellationTokenSource Cancel { get; } = new();

        public void Dispose()
        {
            Stop.Dispose();
            Cancel.Dispose();
        }
    }
}
