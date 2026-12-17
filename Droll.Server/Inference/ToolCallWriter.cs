using System.Text.Json;

namespace Droll.Server.Inference;

public class ToolCallWriter(int index, Action<GenerationEvent> emit)
{
    private const string NameStart = "{\"name\": ";
    private const string ArgumentsStart = ", \"arguments\": ";
    private string _pending = "";
    private bool _started;

    public void Add(string text)
    {
        _pending += text;
        if (!_started)
        {
            var arguments = _pending.IndexOf(ArgumentsStart, StringComparison.Ordinal);
            if (arguments < 0) return;
            var name = JsonSerializer.Deserialize<string>(_pending[NameStart.Length..arguments])!;
            emit(new ToolCallStarted(index, "call_" + Guid.NewGuid().ToString("N")[..24], name));
            _pending = _pending[(arguments + ArgumentsStart.Length)..];
            _started = true;
        }
        var held = _pending.Length > 1 && char.IsLowSurrogate(_pending[^1]) ? 2 : 1;
        if (_pending.Length <= held) return;
        emit(new ToolArgumentsDelta(index, _pending[..^held]));
        _pending = _pending[^held..];
    }
}
