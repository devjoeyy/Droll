using System.Text.RegularExpressions;

namespace Droll.Server.Inference;

public class OutputRouter(bool startsThinking, bool toolsAllowed, IReadOnlyList<string> stops)
{
    public enum Signal { None, ToolCall, Stop }

    private string _pending = "";
    private bool _thinking = startsThinking;
    private bool _skipWhitespace = true;
    private bool _afterToolCall;
    private bool _skipLineBreaks;

    public string Remainder { get; private set; } = "";
    public bool Thinking => _thinking;

    public Signal Add(string text, List<GenerationEvent> output)
    {
        _pending += text;
        while (true)
        {
            if (_thinking)
            {
                if (_skipLineBreaks)
                {
                    _pending = _pending.TrimStart('\n');
                    if (_pending.Length == 0) return Signal.None;
                    _skipLineBreaks = false;
                }
                var end = _pending.IndexOf(PromptBuilder.ThinkEnd, StringComparison.Ordinal);
                if (end < 0)
                {
                    EmitReasoning(_pending.Length - HeldBack(_pending, "\n" + PromptBuilder.ThinkEnd, PromptBuilder.ThinkEnd), output);
                    return Signal.None;
                }
                EmitReasoning(end > 0 && _pending[end - 1] == '\n' ? end - 1 : end, output);
                _pending = _pending[(_pending.IndexOf(PromptBuilder.ThinkEnd, StringComparison.Ordinal) + PromptBuilder.ThinkEnd.Length)..];
                _thinking = false;
                continue;
            }

            if (_skipWhitespace || _afterToolCall)
            {
                _pending = _pending.TrimStart();
                if (_pending.Length == 0) return Signal.None;
            }
            if (_skipWhitespace && !_afterToolCall)
            {
                if (_pending.StartsWith(PromptBuilder.ThinkStart, StringComparison.Ordinal))
                {
                    _pending = _pending[PromptBuilder.ThinkStart.Length..];
                    _thinking = _skipLineBreaks = true;
                    continue;
                }
                if (PromptBuilder.ThinkStart.StartsWith(_pending, StringComparison.Ordinal)) return Signal.None;
            }
            break;
        }

        var opening = toolsAllowed ? ToolCallOpening.Find(_pending) : Match.Empty;
        var tool = opening.Success ? opening.Index : -1;
        var stop = stops.Select(s => _pending.IndexOf(s, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();

        if (_afterToolCall && tool != 0) return UnfinishedToolCallOpening() == _pending.Length ? Signal.None : Signal.Stop;

        if (stop >= 0 && (tool < 0 || stop < tool))
        {
            EmitContent(stop, output);
            _pending = "";
            return Signal.Stop;
        }
        if (tool >= 0)
        {
            EmitContent(tool, output);
            Remainder = _pending[opening.Length..];
            _pending = "";
            return Signal.ToolCall;
        }
        EmitContent(_pending.Length - Math.Max(HeldBack(_pending, [.. stops]), UnfinishedToolCallOpening()), output);
        return Signal.None;
    }

    private int UnfinishedToolCallOpening() =>
        toolsAllowed ? Math.Max(HeldBack(_pending, ToolCallOpening.Tags), ToolCallOpening.LengthWaitingForJson(_pending)) : 0;

    public void AfterToolCall() => _afterToolCall = true;

    public void Flush(List<GenerationEvent> output)
    {
        if (_thinking) EmitReasoning(_pending.Length, output);
        else if (!_afterToolCall) EmitContent(_pending.Length, output);
        _pending = "";
    }

    private void EmitReasoning(int length, List<GenerationEvent> output)
    {
        if (length > 0) output.Add(new ReasoningDelta(_pending[..length]));
        _pending = _pending[length..];
    }

    private void EmitContent(int length, List<GenerationEvent> output)
    {
        if (length > 0)
        {
            output.Add(new ContentDelta(_pending[..length]));
            _skipWhitespace = false;
        }
        _pending = _pending[length..];
    }

    private static int HeldBack(string text, params string[] tags)
    {
        var longest = 0;
        foreach (var tag in tags)
        {
            for (var length = Math.Min(tag.Length - 1, text.Length); length > longest; length--)
            {
                if (text.AsSpan(text.Length - length).SequenceEqual(tag.AsSpan(0, length))) longest = length;
            }
        }
        return longest;
    }
}
