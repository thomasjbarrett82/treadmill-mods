using System;
using System.Linq;
using RedDeadRun2.Core;
using Xunit;

public class TextTests
{
    [Fact]
    public void Wraps_without_losing_text()
    {
        const string text = "Your character walks and runs for half a minute. Do this once.";
        var lines = TextLayout.Wrap(text, 8);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(TextLayout.Width(l) <= 8));
        Assert.Equal(text, string.Join(" ", lines));
        Assert.Equal(new[] { "a", "b c" }, TextLayout.Wrap("a\nb c", 20));
        Assert.Equal(new[] { "" }, TextLayout.Wrap("", 20));
    }

    [Fact]
    public void Breaks_a_word_that_is_too_long()
    {
        string path = @"C:\" + new string('x', 100);
        var lines = TextLayout.Wrap("In " + path, 10);
        Assert.All(lines, l => Assert.True(TextLayout.Width(l) <= 10));
        Assert.Equal("In" + path, string.Concat(lines));
        Assert.Equal(new[] { "a", "b" }, TextLayout.Wrap("ab", 0.1)); // never endless
    }

    static Spot S(double x, double y) => new(x, y, 0);

    [Fact]
    public void Path_line_keeps_the_corners()
    {
        var line = Enumerable.Range(0, 101).Select(i => S(i * 10, 0)).Concat(Enumerable.Range(1, 100).Select(i => S(1000, i * 10))).ToList();
        Assert.Equal(new[] { (0.0, 0.0), (1000, 0), (1000, 1000) }, PathLine.Simplify(line, 20).Select(s => (s.X, s.Y)));
        Assert.True(PathLine.Simplify(Enumerable.Range(0, 500).Select(i => S(i * 5, 50 * Math.Sin(i / 7.0))).ToList(), 20).Count <= 20);
        Assert.Empty(PathLine.Simplify(Array.Empty<Spot>(), 20));
    }

    [Fact]
    public void Places_are_on_the_map_and_named_once()
    {
        Assert.Equal(Place.All.Count, Place.All.Select(p => p.Name).Distinct().Count());
        Assert.All(Place.All, p => { Assert.InRange(p.At.X, -6500, 3500); Assert.InRange(p.At.Y, -4000, 3000); });
    }
}
