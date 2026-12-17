using LLama;
using LLama.Native;

namespace Droll.Server.Inference;

public class TokenCache(LLamaContext context)
{
    private const int ChunkSize = 512;
    private static readonly LLamaSeqId Sequence = LLamaSeqId.Zero;

    private readonly SafeLlamaModelHandle _model = context.NativeHandle.ModelHandle;
    private readonly LLamaBatch _batch = new();
    private readonly List<LLamaToken> _tokens = [];

    public int Count => _tokens.Count;
    public int Capacity => (int)context.ContextSize;
    public int LogitsIndex => _batch.TokenCount - 1;

    public int Load(IReadOnlyList<LLamaToken> prompt, Action<int> progress, CancellationToken token)
    {
        var (keep, from) = FindReusable(prompt);
        if (!TryTruncate(keep))
        {
            Clear();
            from = 0;
        }
        for (var i = from; i < prompt.Count; i += ChunkSize)
        {
            token.ThrowIfCancellationRequested();
            progress(i);
            Append(prompt.Skip(i).Take(ChunkSize).ToArray());
        }
        progress(prompt.Count);
        return from;
    }

    public void Append(params ReadOnlySpan<LLamaToken> tokens)
    {
        _batch.Clear();
        for (var i = 0; i < tokens.Length; i++) _batch.Add(tokens[i], _tokens.Count + i, Sequence, i == tokens.Length - 1);
        var result = context.NativeHandle.Decode(_batch);
        if (result != DecodeResult.Ok)
        {
            Clear();
            throw new InvalidOperationException($"The model could not process its input ({result}). {NativeRuntime.TakeLastError()}".Trim());
        }
        foreach (var t in tokens) _tokens.Add(t);
    }

    public void Clear()
    {
        context.NativeHandle.MemoryClear();
        _tokens.Clear();
    }

    private bool TryTruncate(int count)
    {
        if (count == _tokens.Count) return true;
        if (count == 0) return false;
        context.NativeHandle.MemorySequenceRemove(Sequence, count, -1);
        if (context.NativeHandle.MemorySequenceMaxPosition(Sequence).Value != count - 1) return false;
        _tokens.RemoveRange(count, _tokens.Count - count);
        return true;
    }

    private (int Keep, int From) FindReusable(IReadOnlyList<LLamaToken> prompt) =>
        FindReusable(_tokens.Select(t => (int)t).ToList(), prompt.Select(t => (int)t).ToList(), Piece);

    internal static (int Keep, int From) FindReusable(IReadOnlyList<int> cached, IReadOnlyList<int> prompt, Func<int, byte[]?> piece)
    {
        int c = 0, p = 0;
        var best = (Keep: 0, From: 0);
        while (c < cached.Count && p < prompt.Count)
        {
            if (cached[c] == prompt[p])
            {
                c++;
                p++;
            }
            else if (!TryMatchText(cached, prompt, piece, ref c, ref p)) break;
            if (p < prompt.Count) best = (c, p);
        }
        return best;
    }

    private static bool TryMatchText(IReadOnlyList<int> cached, IReadOnlyList<int> prompt, Func<int, byte[]?> piece, ref int c, ref int p)
    {
        var left = new List<byte>();
        var right = new List<byte>();
        var compared = 0;
        while (left.Count == 0 || left.Count != right.Count)
        {
            var takeLeft = left.Count <= right.Count;
            var (side, tokens) = takeLeft ? (left, cached) : (right, prompt);
            var index = takeLeft ? c++ : p++;
            if (index >= tokens.Count) return false;
            var bytes = piece(tokens[index]);
            if (bytes == null || bytes.Length == 0) return false;
            side.AddRange(bytes);
            for (; compared < Math.Min(left.Count, right.Count); compared++)
                if (left[compared] != right[compared]) return false;
        }
        return true;
    }

    private readonly Dictionary<int, byte[]?> _pieces = [];
    private byte[]? Piece(int id)
    {
        if (_pieces.TryGetValue(id, out var known)) return known;
        LLamaToken token = id;
        byte[]? piece = null;
        if (!token.IsControl(_model))
        {
            var buffer = new byte[64];
            var length = (int)_model.TokenToSpan(token, buffer, 0, true);
            if (length > buffer.Length) length = (int)_model.TokenToSpan(token, buffer = new byte[length], 0, true);
            piece = buffer[..length];
        }
        return _pieces[id] = piece;
    }
}
