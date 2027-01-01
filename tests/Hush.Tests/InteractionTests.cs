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
        var interaction = new Interaction((token, _, progress) =>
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
        var interaction = new Interaction((_, _, _) =>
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
        var interaction = new Interaction((_, _, _) => Task.FromResult(" \t "), copy: copied.Add);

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
        var interaction = new Interaction((_, token, _) => { cancellation = token; return result.Task; }, copy: copied.Add);

        var turn = interaction.ToggleDictationAsync();
        interaction.Close();
        result.SetResult("late transcript");
        await turn;

        Assert.True(cancellation.IsCancellationRequested);
        Assert.Empty(copied);
    }

    private static TaskCompletionSource<string> PendingTranscript() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
