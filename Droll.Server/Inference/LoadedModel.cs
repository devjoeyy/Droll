using Droll.Server.Configuration;
using Droll.Server.Models;
using LLama;
using LLama.Abstractions;
using LLama.Common;
using LLama.Exceptions;
using LLama.Native;
using LLama.Sampling;
using System.Diagnostics;
using System.Text;

namespace Droll.Server.Inference;

// Only whoever holds its turn (see ModelManager) may use it
public sealed class LoadedModel : IDisposable
{
    private const int RollbackTokens = 8;
    private const string GpuLost = "The connection to the GPU was lost. Restart the Droll server to load models again.";

    private readonly LLamaWeights _weights;
    private readonly LLamaContext _context;
    private readonly TokenCache _cache;

    private LoadedModel(ModelInfo info, ModelOptions options, OffloadPlan plan, LLamaWeights weights, LLamaContext context)
    {
        Info = info;
        Options = options;
        Plan = plan;
        _weights = weights;
        _context = context;
        _cache = new TokenCache(context);
    }

    public ModelInfo Info { get; }
    public ModelOptions Options { get; }
    public OffloadPlan Plan { get; }
    public int ContextSize => _cache.Capacity;
    public int TokensInMemory => _cache.Count;

    public static async Task<LoadedModel> LoadAsync(ModelInfo info, ModelOptions options, int contextSize, OffloadPlan plan, IProgress<float> progress, CancellationToken token)
    {
        var parameters = new ModelParams(info.Path)
        {
            ContextSize = (uint)contextSize,
            GpuLayerCount = plan.GpuLayers,
            LoadMode = LLamaLoadMode.MemoryMap,
            BatchSize = 512,
            UBatchSize = 512,
            RecurrentRollbackSnapshots = RollbackTokens,
        };
        if (plan.CpuExpertLayers > 0)
            parameters.TensorBufferOverrides.Add(new TensorBufferOverride($@"blk\.({string.Join('|', Enumerable.Range(0, plan.CpuExpertLayers))})\.ffn_.*_exps", "CPU"));

        if (NativeRuntime.GpuLost) throw new InvalidOperationException(GpuLost);
        NativeRuntime.TakeLastError();
        LLamaWeights? weights = null;
        LLamaContext? context = null;
        try
        {
            weights = await LLamaWeights.LoadFromFileAsync(parameters, token, progress);
            context = weights.CreateContext(parameters);
            if (context.NativeHandle.IsInvalid) throw new InvalidOperationException("failed to create context");
            return new LoadedModel(info, options, plan, weights, context);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            context?.Dispose();
            weights?.Dispose();
            var reason = NativeRuntime.GpuLost ? GpuLost : NativeRuntime.TakeLastError();
            throw new InvalidOperationException(reason.Length > 0 ? reason : e.Message, e);
        }
    }

    public void Generate(ChatRequest request, Action<GenerationEvent> emit, CancellationToken token)
    {
        var grammar = request.Grammar;
        var toolGrammar = request.Tools.Count > 0 && request.ToolChoice != ToolChoice.None ? JsonSchemaGrammar.ForToolCall(request.Tools) : null;
        foreach (var gbnf in new[] { grammar, toolGrammar })
        {
            if (gbnf != null && !NativeRuntime.IsValidGrammar(_weights.NativeHandle, gbnf))
                throw new ChatRequestException("invalid_schema", "A JSON schema in the request cannot be turned into a grammar.");
        }

        var prompt = Tokenize(PromptBuilder.Build(request, Info.CanThink, ApplyTemplate));
        if (prompt.Count >= ContextSize)
            throw new ChatRequestException("context_length_exceeded", $"The conversation has {prompt.Count} tokens, but the context of {Info.Id} is {ContextSize}.");

        var clock = Stopwatch.StartNew();
        var reused = _cache.Load(prompt, done => emit(new PromptProgress(done, prompt.Count)), token);
        var promptTime = clock.Elapsed;
        clock.Restart();

        var generated = 0;
        var limit = Math.Min(request.MaxTokens, ContextSize - prompt.Count);
        Usage Usage() => new(prompt.Count, reused, generated, promptTime, clock.Elapsed, ContextSize);

        var events = new List<GenerationEvent>();
        void Send()
        {
            events.ForEach(emit);
            events.Clear();
        }

        var loop = new LoopDetector();
        var looping = false;

        bool Sample(DefaultSamplingPipeline sampler, out LLamaToken next)
        {
            token.ThrowIfCancellationRequested();
            next = default;
            if (generated >= limit || _cache.Count >= ContextSize) return false;
            next = sampler.Sample(_context.NativeHandle, _cache.LogitsIndex);
            generated++;
            looping = loop.Add((int)next, _weights.Vocab.LLamaTokenToString(next, false) ?? "");
            return !looping;
        }

        using var free = CreateSampler(request, grammar);
        var router = new OutputRouter(Info.CanThink && request.Thinking, toolGrammar != null, request.Stop);
        var decoder = NewDecoder();
        var toolCalls = 0;
        var inToolCall = request.ToolChoice == ToolChoice.Required;
        while (true)
        {
            if (inToolCall)
            {
                if (!WriteToolCall())
                {
                    Send();
                    emit(new Finished("length", Usage(), looping));
                    return;
                }
                toolCalls++;
                inToolCall = false;
                if (!request.ParallelToolCalls || request.ToolChoice == ToolChoice.Required) break;
                router.AfterToolCall();
                decoder = NewDecoder();
            }

            if (!Sample(free, out var next))
            {
                router.Flush(events);
                Send();
                emit(new Finished("length", Usage(), looping));
                return;
            }
            if (next.IsEndOfGeneration(_weights.NativeHandle)) break;

            decoder.Add(next);
            var text = decoder.Read();
            var signal = router.Add(text, events);
            Send();
            if (signal == OutputRouter.Signal.Stop) break;
            if (signal == OutputRouter.Signal.ToolCall)
            {
                if (router.Remainder.Length == 0) _cache.Append([next, .. TokenizeText("\n")]);
                else _cache.Append(TokenizeText(text[..^router.Remainder.Length] + "\n"));
                inToolCall = true;
            }
            else _cache.Append(next);
        }
        router.Flush(events);
        Send();
        emit(new Finished(toolCalls > 0 ? "tool_calls" : "stop", Usage()));

        bool WriteToolCall()
        {
            using var sampler = CreateSampler(request, toolGrammar);
            var call = new ToolCallWriter(toolCalls, emit);
            var json = NewDecoder();
            while (true)
            {
                if (!Sample(sampler, out var next)) return false;
                if (next.IsEndOfGeneration(_weights.NativeHandle)) break;
                json.Add(next);
                _cache.Append(next);
                call.Add(json.Read());
            }
            if (_cache.Count + 8 < ContextSize) _cache.Append(TokenizeText($"\n{PromptBuilder.ToolCallEnd}"));
            return true;
        }
    }

    public void Dispose()
    {
        _context.Dispose();
        _weights.Dispose();
    }

    private static DefaultSamplingPipeline CreateSampler(ChatRequest request, string? gbnf) => new()
    {
        Temperature = request.Temperature,
        TopP = request.TopP,
        TopK = request.TopK,
        MinP = 0,
        Seed = request.Seed ?? (uint)Random.Shared.NextInt64(uint.MaxValue),
        Grammar = gbnf == null ? null : new Grammar(gbnf, "root"),
        GrammarOptimization = DefaultSamplingPipeline.GrammarOptimizationMode.Basic,
    };

    private StreamingTokenDecoder NewDecoder() => new(Encoding.UTF8, _weights) { DecodeSpecialTokens = true };

    private LLamaToken[] TokenizeText(string text) => _weights.NativeHandle.Tokenize(text, false, true, Encoding.UTF8);

    private List<LLamaToken> Tokenize(List<PromptPart> parts)
    {
        var tokens = new List<LLamaToken>();
        for (var i = 0; i < parts.Count; i++)
            tokens.AddRange(_weights.NativeHandle.Tokenize(parts[i].Text, i == 0, parts[i].Markup, Encoding.UTF8));
        return tokens;
    }

    private string ApplyTemplate(IReadOnlyList<(string Role, string Content)> messages)
    {
        string Apply(LLamaTemplate template)
        {
            template.AddAssistant = true;
            foreach (var (role, content) in messages) template.Add(role, content);
            return Encoding.UTF8.GetString(template.Apply());
        }

        try
        {
            return Apply(new LLamaTemplate(_weights));
        }
        catch (MissingTemplateException)
        {
            return Apply(new LLamaTemplate("chatml"));
        }
    }
}
