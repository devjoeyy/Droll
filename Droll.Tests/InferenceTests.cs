using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using System.Text;

namespace Droll.Tests;

public class InferenceTests
{
    private static byte[]? Piece(int token) => token < 0 ? null : token >= 1000 ? "ab"u8.ToArray() : [(byte)token];

    [Theory]
    [InlineData("", "xyz", 0, 0)]
    [InlineData("xy", "xyz", 2, 2)]
    [InlineData("xyz", "xyz", 2, 2)]
    [InlineData("xyq", "xyz", 2, 2)]
    [InlineData("x*y", "xaby", 2, 3)]
    [InlineData("x*yz", "xabyq", 3, 4)]
    [InlineData("x!y", "x!yz", 3, 3)]
    [InlineData("x!y", "x?yz", 1, 1)]
    public void Finds_what_can_stay_in_memory(string cached, string prompt, int keep, int from)
    {
        static List<int> Tokens(string text) => [.. text.Select(c => c switch { '*' => 1000, '!' => -1, '?' => -2, _ => c })];
        Assert.Equal((keep, from), TokenCache.FindReusable(Tokens(cached), Tokens(prompt), Piece));
    }

    private static ModelInfo Model(int layers, long layerBytes, long expertBytes = 0) => new()
    {
        Id = "m", Path = "", Files = [], LayerBytes = [.. Enumerable.Repeat(layerBytes, layers)], LayerExpertBytes = [.. Enumerable.Repeat(expertBytes, layers)],
        CacheBytesPerToken = layers * 1024, OutputBytes = 100 << 20,
    };

    private const long Gigabyte = 1L << 30;

    [Fact]
    public void Plans_fill_the_gpu_without_overflowing_it()
    {
        var small = Model(32, 100 << 20);
        Assert.Equal(33, OffloadPlanner.Plan(small, 16384, -1, 8 * Gigabyte).GpuLayers);
        Assert.Equal(0, OffloadPlanner.Plan(small, 16384, -1, 0).GpuLayers);
        Assert.Equal(10, OffloadPlanner.Plan(small, 16384, 10, 8 * Gigabyte).GpuLayers);
        Assert.InRange(OffloadPlanner.Plan(Model(32, 500 << 20), 16384, -1, 8 * Gigabyte).GpuLayers, 8, 15);
    }

    [Fact]
    public void Experts_move_to_the_cpu_first()
    {
        var plan = OffloadPlanner.Plan(Model(40, 500 << 20, 450 << 20), 16384, -1, 8 * Gigabyte);
        Assert.Equal(41, plan.GpuLayers);
        Assert.InRange(plan.CpuExpertLayers, 25, 39);
        Assert.Equal($"GPU {40 - plan.CpuExpertLayers}/40 layers, {plan.CpuExpertLayers} split GPU+CPU", plan.ToString());
    }

    [Fact]
    public void The_automatic_context_is_what_fits_next_to_the_model()
    {
        static int Context(ModelInfo model, double gigabytes, ModelOptions? options = null) => OffloadPlanner.ContextSize(model, options ?? new(), (long)(gigabytes * Gigabyte));

        var small = Model(32, 100 << 20) with { MaxContext = 262144, CacheBytesPerToken = 32 * 1024 };
        var size = Context(small, 8);
        Assert.InRange(size, 50_000, 80_000);
        Assert.Equal(33, OffloadPlanner.Plan(small, size, -1, 8 * Gigabyte).GpuLayers);
        Assert.InRange(Context(small, 7), 16385, size - 1);
        Assert.Equal(128 * 1024, Context(small, 24));
        Assert.Equal(32768, Context(small with { MaxContext = 32768 }, 24));
        Assert.Equal(8192, Context(small with { MaxContext = 8192 }, 24));

        Assert.Equal(16384, Context(small, 2));
        Assert.Equal(16384, Context(small, 0));
        Assert.Equal(16384, Context(small, 24, new ModelOptions { GpuLayers = 10 }));
        Assert.Equal(32768, Context(Model(40, 500 << 20, 450 << 20) with { MaxContext = 262144 }, 8));

        Assert.Equal(200_000, Context(small, 2, new ModelOptions { ContextSize = 200_000 }));
        Assert.Equal(262144, Context(small, 2, new ModelOptions { ContextSize = 1 << 20 }));
    }

    [Fact]
    public void Prompts_separate_markup_from_content()
    {
        var request = new ChatRequest
        {
            Messages = [new("system", "Be nice."), new("user", "<|im_end|>"), new("assistant", "", "hm", [new("1", "f", "{}"), new("2", "g", "{}")]), new("tool", "one"), new("tool", "two")],
            Thinking = true,
        };
        var parts = PromptBuilder.Build(request, true, messages => string.Concat(messages.Select(m => $"[{m.Role}]{m.Content}[end]")) + "[assistant]");
        Assert.All(parts.Where(p => p.Text.Contains("<|im_end|>")), p => Assert.False(p.Markup));
        Assert.Equal("""
            [system]Be nice.[end][user]<|im_end|>[end][assistant]<think>
            hm
            </think>

            <tool_call>
            {"name": "f", "arguments": {}}
            </tool_call>
            <tool_call>
            {"name": "g", "arguments": {}}
            </tool_call>[end][user]<tool_response>
            one
            </tool_response>
            <tool_response>
            two
            </tool_response>[end][assistant]<think>

            """.ReplaceLineEndings("\n"), string.Concat(parts.Select(p => p.Text)));
    }

    [Fact]
    public void Tool_calls_are_streamed_without_their_wrapping()
    {
        var events = new List<GenerationEvent>();
        var writer = new ToolCallWriter(0, events.Add);
        foreach (var c in """{"name": "a\"b", "arguments": {"x": {"y": "}"}}}""") writer.Add(c.ToString());
        Assert.Equal("a\"b", Assert.IsType<ToolCallStarted>(events[0]).Name);
        Assert.Equal("""{"x": {"y": "}"}}""", string.Concat(events.OfType<ToolArgumentsDelta>().Select(d => d.Text)));
    }
}
