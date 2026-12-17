using Droll.Server.Inference;
using System.Text.Json;

namespace Droll.Tests;

public class ToolCallWriterTests
{
    [Theory]
    [InlineData("{\"text\": \"a 🎄 b\"}")]
    [InlineData("{\"text\": \"🎄🎁\"}")]
    [InlineData("{\"text\": \"日本 é\"}")]
    [InlineData("{}")]
    public void Arguments_arrive_whole(string arguments)
    {
        var call = $"{{\"name\": \"write_file\", \"arguments\": {arguments}}}";
        var sizes = new[] { 1, 2, 3, 7, call.Length };
        foreach (var size in sizes)
        {
            var events = new List<GenerationEvent>();
            var writer = new ToolCallWriter(0, events.Add);
            var pending = "";
            foreach (var rune in call.EnumerateRunes())
            {
                pending += rune;
                if (pending.Length < size) continue;
                writer.Add(pending);
                pending = "";
            }
            writer.Add(pending);
            Assert.Equal("write_file", events.OfType<ToolCallStarted>().Single().Name);
            Assert.Equal(arguments, string.Concat(events.OfType<ToolArgumentsDelta>().Select(d => JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(d.Text)))));
        }
    }
}
