namespace Hush.Tests;

public sealed class SelectionTests
{
    [Fact]
    public void ReadsOnlyTheFocusedEditor()
    {
        var root = new Element("other document");
        var focus = new Element("selected text", root, Editor: true);
        var reads = new List<Element>();

        Assert.Equal("selected text", Read(root, focus, reads));
        Assert.Equal([focus], reads);
    }

    [Fact]
    public void ACollapsedEditorSelectionCannotReadFromAnAncestor()
    {
        var root = new Element("unrelated selection");
        var focus = new Element("", root, Editor: true);
        var reads = new List<Element>();

        Assert.Empty(Read(root, focus, reads));
        Assert.Equal([focus], reads);
    }

    [Fact]
    public void PasswordAncestorsPreventAnyTextRead()
    {
        var root = new Element(null);
        var password = new Element(null, root, Password: true);
        var focus = new Element("must not read", password, Editor: true);
        var reads = new List<Element>();

        Assert.Empty(Read(root, focus, reads));
        Assert.Empty(reads);
    }

    [Fact]
    public void AControlOutsideTheForegroundWindowIsNeverRead()
    {
        var root = new Element("foreground");
        var focus = new Element("different window", Editor: true);
        var reads = new List<Element>();

        Assert.Empty(Read(root, focus, reads));
        Assert.Empty(reads);
    }

    [Fact]
    public void ASelectionBecomesInvalidWhenFocusChanges()
    {
        var root = new Element(null);
        var focus = new Element("stale text", root, Editor: true);
        var reads = new List<Element>();

        Assert.Empty(Read(root, focus, reads, stillFocused: false));
        Assert.Equal([focus], reads);
    }

    [Fact]
    public void NormalizationDoesNotSplitASurrogatePairAtTheLimit()
    {
        var prefix = new string('x', 9_999);
        Assert.Equal(prefix, SelectedText.Normalize(prefix + "\U0001F642 tail"));
    }

    private static string Read(Element root, Element focus, List<Element> reads, bool stillFocused = true) =>
        SelectedText.ReadFocused(root, focus, element => element.Parent, element => element.Password,
            element => element.Editor, element => { reads.Add(element); return element.Selection; }, () => stillFocused);

    private sealed record Element(string? Selection, Element? Parent = null, bool Editor = false, bool Password = false);
}
