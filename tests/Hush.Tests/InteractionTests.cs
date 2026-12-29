using System.ComponentModel;

namespace Hush.Tests;

public sealed class InteractionTests
{
    [Fact]
    public async Task StopCopiesOnlyTheFinalTranscript()
    {
        var result = PendingTranscript();
        var previewSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var copied = new List<string>();
        CancellationToken stop = default;
        IProgress<RecordingUpdate>? updates = null;
        var interaction = New((token, _, progress) =>
        {
            stop = token;
            updates = progress;
            return result.Task;
        }, copy: copied.Add);
        interaction.Changed += view =>
        {
            if (view.Body == "provisional")
            {
                previewSeen.TrySetResult();
            }
        };

        var turn = interaction.ToggleDictationAsync();
        updates!.Report(new("provisional"));
        await previewSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(copied);

        await interaction.ToggleDictationAsync();
        await interaction.ToggleDictationAsync();
        Assert.True(stop.IsCancellationRequested);
        updates.Report(new("late preview"));
        result.SetResult(" gotowy tekst ");
        await turn;

        Assert.Equal(["gotowy tekst"], copied);
        Assert.Equal(Icon.Copied, interaction.View.Icon);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BusyClipboardKeepsTextForAnExplicitRetryOrDiscard(bool retry)
    {
        var recordings = 0;
        var attempts = new List<string>();
        var interaction = New((_, _, _) =>
        {
            recordings++;
            return Task.FromResult("keep this");
        }, copy: text =>
        {
            attempts.Add(text);
            if (attempts.Count == 1)
            {
                throw new Win32Exception(5);
            }
        });

        await interaction.ToggleDictationAsync();
        Assert.True(interaction.CanDiscard);
        Assert.Equal("keep this", interaction.View.Body);
        if (retry)
        {
            await interaction.ToggleDictationAsync();
            Assert.Equal(["keep this", "keep this"], attempts);
        }
        else
        {
            interaction.Discard();
            Assert.Equal(["keep this"], attempts);
            Assert.Empty(interaction.View.Body);
        }
        Assert.False(interaction.CanDiscard);
        Assert.Equal(1, recordings);
    }

    [Fact]
    public async Task ABlankTranscriptDoesNotChangeTheClipboard()
    {
        var copied = new List<string>();
        var interaction = New((_, _, _) => Task.FromResult(" \t "), copy: copied.Add);

        await interaction.ToggleDictationAsync();

        Assert.Empty(copied);
        Assert.Equal("No speech to copy", interaction.View.Title);
    }

    [Fact]
    public async Task QuittingDiscardsAResultThatArrivesAfterCancellation()
    {
        var result = PendingTranscript();
        var copied = new List<string>();
        CancellationToken cancellation = default;
        var interaction = New((_, token, _) => { cancellation = token; return result.Task; }, copy: copied.Add);

        var turn = interaction.ToggleDictationAsync();
        interaction.Close();
        result.SetResult("late transcript");
        await turn;

        Assert.True(cancellation.IsCancellationRequested);
        Assert.Empty(copied);
    }

    [Fact]
    public async Task AnUnsupportedSelectionNeverFallsBackToTheClipboard()
    {
        var spoken = new List<string>();
        var clipboardReads = 0;
        var interaction = New(
            select: (handle, _) => { Assert.Equal((nint)17, handle); return Task.FromResult(""); },
            read: () => { clipboardReads++; return " copied\t deliberately "; },
            speak: (text, _, _) => { spoken.Add(text); return Task.CompletedTask; });

        await interaction.ReadAsync(17);
        Assert.Empty(spoken);
        Assert.Equal(0, clipboardReads);

        await interaction.ReadAsync(fromClipboard: true);
        Assert.Equal(["copied deliberately"], spoken);
        Assert.Equal(1, clipboardReads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TogglingReadAloudStopsPlaybackInsteadOfOpeningTheMicrophone(bool clickMic)
    {
        var recordings = 0;
        CancellationToken playbackToken = default;
        var interaction = New(
            record: (_, _, _) => { recordings++; return Task.FromResult(""); },
            select: (_, _) => Task.FromResult("The selected text"),
            speak: (_, token, _) => { playbackToken = token; return Task.Delay(Timeout.Infinite, token); });

        var turn = interaction.ReadAsync(17);
        if (clickMic)
        {
            await interaction.ToggleDictationAsync();
        }
        else
        {
            await interaction.ReadAsync(17);
        }
        await turn.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(playbackToken.IsCancellationRequested);
        Assert.False(interaction.IsReading);
        Assert.Equal("Stopped", interaction.View.Title);
        Assert.Equal(0, recordings);
    }

    [Fact]
    public async Task DictationBlocksSelectionAndPlayback()
    {
        var result = PendingTranscript();
        var selections = 0;
        var interaction = New((_, _, _) => result.Task,
            select: (_, _) => { selections++; return Task.FromResult("not now"); },
            speak: (_, _, _) => throw new InvalidOperationException("Playback should not start."));

        var turn = interaction.ToggleDictationAsync();
        await interaction.ReadAsync(17);
        result.SetResult("");
        await turn;

        Assert.Equal(0, selections);
    }

    [Fact]
    public async Task ReadAloudStaysPreparingUntilTheSpeakerStarts()
    {
        var playback = PendingTranscript();
        var playing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action? start = null;
        var interaction = New(select: (_, _) => Task.FromResult("The selected text"),
            speak: (_, _, started) => { start = started; return playback.Task; });
        interaction.Changed += view =>
        {
            if (view.Title == "Reading aloud")
            {
                playing.TrySetResult();
            }
        };

        var turn = interaction.ReadAsync(17);
        Assert.Equal("Preparing to read", interaction.View.Title);
        start!();
        await playing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        playback.SetResult("");
        await turn;

        Assert.False(interaction.IsReading);
    }

    private static TaskCompletionSource<string> PendingTranscript() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Interaction New(RecordSpeech? record = null, Func<nint, CancellationToken, Task<string>>? select = null,
        Func<string>? read = null, SpeakSpeech? speak = null, Action<string>? copy = null) =>
        new(record, select ?? ((_, _) => Task.FromResult("")), read ?? (() => ""), speak, copy ?? (_ => { }));
}
