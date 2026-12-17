using Droll.Server.Inference;

namespace Droll.Tests;

public class OutputRouterTests
{
    private static (string Reasoning, string Content, OutputRouter.Signal Signal, int Used) Run(OutputRouter router, string text)
    {
        var output = new List<GenerationEvent>();
        var signal = OutputRouter.Signal.None;
        var used = 0;
        while (used < text.Length && signal == OutputRouter.Signal.None) signal = router.Add(text[used++].ToString(), output);
        if (signal == OutputRouter.Signal.None) router.Flush(output);
        return (string.Concat(output.OfType<ReasoningDelta>().Select(d => d.Text)), string.Concat(output.OfType<ContentDelta>().Select(d => d.Text)), signal, used);
    }

    [Fact]
    public void Reasoning_ends_at_the_tag()
    {
        var result = Run(new(true, true, []), "a < b\n\nso\n</think>\n\nYes, </b> it is");
        Assert.Equal("a < b\n\nso", result.Reasoning);
        Assert.Equal("Yes, </b> it is", result.Content);
    }

    [Fact]
    public void Models_can_start_to_think_on_their_own()
    {
        var result = Run(new(false, true, []), "\n<think>\nhm\n</think>\nok");
        Assert.Equal(("hm", "ok"), (result.Reasoning, result.Content));
    }

    [Fact]
    public void A_tool_call_interrupts_the_text()
    {
        var router = new OutputRouter(false, true, []);
        var output = new List<GenerationEvent>();
        Assert.Equal(OutputRouter.Signal.None, router.Add("Reading <tool", output));
        Assert.Equal(OutputRouter.Signal.ToolCall, router.Add("_call>\n{", output));
        Assert.Equal("\n{", router.Remainder);
        Assert.Equal("Reading ", Assert.IsType<ContentDelta>(Assert.Single(output)).Text);
    }

    [Theory]
    [InlineData("<tools>\n{\"name\"")]
    [InlineData("<function_call>{\"name\"")]
    [InlineData("<function=list_files>")]
    public void Other_openings_of_tool_calls_are_understood(string call)
    {
        var first = Run(new(false, true, []), "Let me look. " + call);
        Assert.Equal((OutputRouter.Signal.ToolCall, "Let me look. "), (first.Signal, first.Content));

        var router = new OutputRouter(false, true, []);
        router.AfterToolCall();
        Assert.Equal(OutputRouter.Signal.ToolCall, Run(router, "\n" + call).Signal);
    }

    [Theory]
    [InlineData("<tools>\n  <hammer/>\n</tools>")]
    [InlineData("Write <tools>")]
    [InlineData("a <function> b")]
    public void Similar_tags_in_an_answer_stay_text(string text)
    {
        var result = Run(new(false, true, []), text);
        Assert.Equal((OutputRouter.Signal.None, text), (result.Signal, result.Content));
    }

    [Fact]
    public void Tool_tags_are_text_when_there_are_no_tools() =>
        Assert.Equal("<tool_call>x", Run(new(false, false, []), "<tool_call>x").Content);

    [Fact]
    public void After_a_tool_call_only_another_one_may_follow()
    {
        var router = new OutputRouter(false, true, []);
        router.AfterToolCall();
        Assert.Equal(OutputRouter.Signal.ToolCall, Run(router, "\n<tool_call>").Signal);

        router = new OutputRouter(false, true, []);
        router.AfterToolCall();
        var made_up = Run(router, "\n<tool_response>the file says</tool_response>");
        Assert.Equal((OutputRouter.Signal.Stop, ""), (made_up.Signal, made_up.Content));
    }

    [Fact]
    public void Stop_texts_are_not_part_of_the_answer()
    {
        var result = Run(new(false, true, ["END"]), "one EN two END three");
        Assert.Equal(("one EN two ", OutputRouter.Signal.Stop), (result.Content, result.Signal));
    }
}
