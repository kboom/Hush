using System.ComponentModel;
using System.Diagnostics;

namespace Hush;

internal enum Icon { Mic, Listening, Working, Copied, Retry }

internal sealed record Overlay(Icon Icon = Icon.Mic, string Title = "", string Body = "",
    string Hint = "", int ClearAfterMs = 0);

internal readonly record struct RecordingUpdate(string Text, bool Finishing = false);

internal delegate Task<string> RecordSpeech(
    CancellationToken stop, CancellationToken cancel, IProgress<RecordingUpdate> progress);

internal sealed class Interaction(RecordSpeech? record, Action<string> copy)
{
    private Turn? turn;
    private string? pendingText;

    public Overlay View { get; private set; } = new();
    public bool CanDiscard => pendingText is not null;
    public event Action<Overlay>? Changed;

    public async Task ToggleDictationAsync()
    {
        if (turn is { } active)
        {
            ShowFinishing();
            active.Stop.Cancel();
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

        using var current = new Turn();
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
            Trace.TraceWarning("Hush interaction failed: {0}", error.GetType().Name);
            if (turn == current)
            {
                Notice("Hush could not finish", "Microphone or local recognition unavailable");
            }
        }
        finally
        {
            Finish(current);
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

    private void Show(Overlay view)
    {
        View = view;
        Changed?.Invoke(view);
    }

    private sealed class Turn : IDisposable
    {
        public CancellationTokenSource Stop { get; } = new();
        public CancellationTokenSource Cancel { get; } = new();

        public void Dispose()
        {
            Stop.Dispose();
            Cancel.Dispose();
        }
    }
}
