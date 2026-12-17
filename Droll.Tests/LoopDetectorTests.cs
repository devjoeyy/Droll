using Droll.Server.Inference;

namespace Droll.Tests;

public class LoopDetectorTests
{
    private static int? LoopsAt(IEnumerable<int> tokens)
    {
        var detector = new LoopDetector();
        var count = 0;
        foreach (var token in tokens)
        {
            count++;
            if (detector.Add(token, token is >= 100 and < 110 ? (token - 100).ToString() : "x")) return count;
        }
        return null;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(120)]
    public void Finds_a_loop(int period)
    {
        var before = Enumerable.Range(1000, 333);
        Assert.Equal(333 + LoopDetector.LoopLength, LoopsAt(before.Concat(Enumerable.Range(0, 5000).Select(i => i % period))));
    }

    [Fact]
    public void Leaves_ordinary_text_alone()
    {
        var random = new Random(1);
        Assert.Null(LoopsAt(Enumerable.Range(0, 8000).Select(_ => random.Next(50))));
        Assert.Null(LoopsAt(Enumerable.Repeat(5, LoopDetector.LoopLength - 1)));
        Assert.Null(LoopsAt(Enumerable.Range(0, 1000).SelectMany(i => new[] { 1, 2, 3, 2000 + i, 4 })));
    }

    [Fact]
    public void Finds_a_loop_that_counts()
    {
        var lines = Enumerable.Range(1, 5000).SelectMany(i => new[] { 1, 2, 3 }.Concat(i.ToString().Select(c => 100 + c - '0')).Append(4)).ToList();
        Assert.InRange(LoopsAt(lines) ?? 0, LoopDetector.CountingLoopLength, LoopDetector.CountingLoopLength * 2);
        Assert.Null(LoopsAt(lines.Take(LoopDetector.CountingLoopLength - 1)));
    }
}
