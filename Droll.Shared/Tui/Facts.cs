namespace Droll.Shared.Tui;

public record Fact(string Label, string Value, string Specifier = "");

public class Facts(int column, Func<IEnumerable<Fact>> facts) : TextView(width => facts().Select(f => ToLine(f, column, width)), Theme.Words)
{
    private static TextLine ToLine(Fact fact, int column, int width) =>
        new([TextSpan.Decor(fact.Label.PadRight(column), "label"), TextSpan.Clip(Cells.Clean(fact.Value).ReplaceLineEndings(" "), width - column, fact.Specifier)]);
}
