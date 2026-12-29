namespace Hush.Tests;

public sealed class PreviewTests
{
    [Fact]
    public void OverlapPreservesStableWordsAndRevisesTheProvisionalTail()
    {
        var preview = new PreviewTranscript();

        Assert.Equal("keep mistake", preview.Update([Word(1, 2, " keep"), Word(5, 6, " mistake")], 0, Samples(10)));
        Assert.Equal("keep corrected",
            preview.Update([Word(0, 0.4, " keep"), Word(3, 4, " corrected")], Samples(2), Samples(12)));
    }

    [Fact]
    public void ASingleShortRegressionIsHeldButASecondOneCanReplaceIt()
    {
        var preview = new PreviewTranscript();
        Assert.Equal("one two three four", preview.Update([Word(1, 2, "one two three four")], 0, Samples(5)));

        Assert.Null(preview.Update([Word(1, 2, "one")], 0, Samples(5)));
        Assert.Equal("one", preview.Update([Word(1, 2, "one")], 0, Samples(5)));
    }

    private static SpeechSegment Word(double start, double end, string text) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), text);

    private static int Samples(int seconds) => WhisperModel.SampleRate * seconds;
}
