namespace Lantern.Tui.Tests;

public class FormattingTests
{
    private static string Show(IEnumerable<TextLine> lines) => string.Join('\n', lines.Select(l => l.Text.TrimEnd()));

    [Fact]
    public void Markdown_becomes_rows()
    {
        var lines = MarkdownRenderer.Render("# Title\nSome **bold** and `code` with a [link](https://a.b).\n\n\n- one\n  1. two\n- [x] done\n\n```cs\nvar a = \"//no\"; // yes\n\n```\nafter", 80);
        Assert.Equal("Title\nSome bold and code with a link (https://a.b).\n\n• one\n  1. two\n☑ done\n\n cs\n var a = \"//no\"; // yes\n\nafter", Show(lines));
        var code = lines.Single(l => l.Text.Contains("var a")).Spans;
        Assert.Equal(MarkdownStyle.Default.String, code.Single(s => s.Text == "\"//no\"").Style);
        Assert.Equal(MarkdownStyle.Default.Comment, code.Single(s => s.Text == "// yes").Style);
    }

    [Theory]
    [InlineData("snake_case_name and 2 * 3 * 4")]
    [InlineData("unfinished **bold")]
    [InlineData("a | b")]
    public void Plain_text_stays(string text) => Assert.Equal(text, Show(MarkdownRenderer.Render(text, 80)));

    [Fact]
    public void Everything_fits_the_width()
    {
        var text = "| Name | What it does |\n|---|---|\n| `a` | " + string.Concat(Enumerable.Repeat("long words ", 20)) + "|\n\n> quote " + new string('x', 100) + "\n\n- 日本語のテキスト日本語のテキスト日本語のテキスト ✅ done 🎄\n```py\n" + new string('y', 100) + "\n```";
        for (var width = 12; width < 90; width++) Assert.All(MarkdownRenderer.Render(text, width), l => Assert.True(Cells.Of(l.Text) <= width, $"{width}: {l.Text}"));
        for (var end = 0; end < text.Length; end++) MarkdownRenderer.Render(text[..end], 40);
    }

    [Fact]
    public void Words_stay_whole() => Assert.Equal("aaa bbb\nccc", Show(TextLayout.Wrap([new TextSpan("aaa bbb ccc")], 8)));

    [Fact]
    public void Nothing_can_hide_in_a_command()
    {
        Assert.Equal("ls \uFFFDfdp.exe", Cells.Clean("ls \u202Efdp.exe"));
        Assert.Equal("a\uFFFD[2Kb", Cells.Clean("a\u001b[2Kb\r"));
        Assert.Equal("ab", Cells.Clean("a\u200Bb"));
    }

    [Theory]
    [InlineData("abc", 3)]
    [InlineData("✅", 2)]
    [InlineData("🎄", 2)]
    [InlineData("日本", 4)]
    [InlineData("▓─é", 3)]
    [InlineData("e\u0301", 1)]
    public void Cells_are_counted(string text, int expected) => Assert.Equal(expected, Cells.Of(text));

    [Fact]
    public void Markdown_takes_its_colors_from_the_style()
    {
        var markdown = new Markdown("", "heading:fg-#010101 code:fg-#020202 codeblock:bg-#030303") { Text = "# a\n`b` c" };
        var terminal = new Terminal(markdown).Draw();
        Assert.Contains("38;2;1;1;1", terminal[0, 0].Style);
        Assert.Contains("38;2;2;2;2", terminal[0, 1].Style);
        markdown.Append("\n```\nd");
        terminal.Draw();
        Assert.Equal(" d", terminal.Row(2));
        Assert.Contains("48;2;3;3;3", terminal[39, 2].Style);
        markdown.Style = DrawStyle.Parse("heading:fg-#040404");
        Assert.Contains("38;2;4;4;4", terminal.Draw()[0, 0].Style);
    }
}
