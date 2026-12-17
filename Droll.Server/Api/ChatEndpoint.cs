using Droll.Server.Inference;
using Droll.Server.Models;
using Droll.Server.Security;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Droll.Server.Api;

public class ChatEndpoint(ModelManager models, ModelLibrary library)
{
    public async Task HandleAsync(HttpContext context, CompletionRequest request)
    {
        var id = string.IsNullOrEmpty(request.Model) ? library.Default?.Id ?? "" : library.Find(request.Model)?.Id ?? request.Model;
        var owner = context.User.FindFirst(SessionAuthentication.DeviceClaim)?.Value ?? "unknown";
        var cancelled = context.RequestAborted;
        try
        {
            var events = await models.StartAsync(id, owner, options => ChatRequestParser.Parse(request, options), cancelled);
            var head = new CompletionResponse($"chatcmpl-{Guid.NewGuid():N}", "", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), id, [], null);
            if (request.Stream) await StreamAsync(context.Response, head, events, request.StreamOptions?.IncludeUsage ?? false, cancelled);
            else await RespondAsync(context.Response, head, events, cancelled);
        }
        catch (OperationCanceledException)
        {
            if (!cancelled.IsCancellationRequested && !context.Response.HasStarted)
                await ApiError.Write(context.Response, StatusCodes.Status503ServiceUnavailable, "server_stopping", "The server is stopping.");
        }
        catch (Exception e) when (!context.Response.HasStarted)
        {
            var (status, code) = Classify(e);
            await ApiError.Write(context.Response, status, code, e.Message);
        }
    }

    private static (int Status, string Code) Classify(Exception e) => e switch
    {
        ChatRequestException request => (StatusCodes.Status400BadRequest, request.Code),
        SchemaException => (StatusCodes.Status400BadRequest, "invalid_schema"),
        ModelNotFoundException => (StatusCodes.Status404NotFound, "model_not_found"),
        _ => (StatusCodes.Status500InternalServerError, "model_failed")
    };

    private static async Task RespondAsync(HttpResponse response, CompletionResponse head, ChannelReader<GenerationEvent> events, CancellationToken token)
    {
        var content = new StringBuilder();
        var reasoning = new StringBuilder();
        var calls = new List<(string Id, string Name, StringBuilder Arguments)>();
        Finished? finished = null;
        await foreach (var e in events.ReadAllAsync(token))
        {
            switch (e)
            {
                case ReasoningDelta d: reasoning.Append(d.Text); break;
                case ContentDelta d: content.Append(d.Text); break;
                case ToolCallStarted c: calls.Add((c.Id, c.Name, new StringBuilder())); break;
                case ToolArgumentsDelta d: calls[d.Index].Arguments.Append(d.Text); break;
                case Finished f: finished = f; break;
            }
        }

        var answer = new AnswerDto
        {
            Role = "assistant",
            Content = content.Length > 0 || calls.Count == 0 ? content.ToString() : null,
            ReasoningContent = reasoning.Length > 0 ? reasoning.ToString() : null,
            ToolCalls = calls.Count == 0 ? null : [.. calls.Select(c => new ToolCallDto(null, c.Id, "function", new FunctionCallDto(c.Name, c.Arguments.ToString())))],
        };
        await response.WriteAsJsonAsync(head with
        {
            Object = "chat.completion",
            Choices = [new ChoiceDto(0, answer, null, finished!.Reason)],
            Usage = ToDto(finished.Usage),
        }, Json.Options, token);
    }

    private static async Task StreamAsync(HttpResponse response, CompletionResponse head, ChannelReader<GenerationEvent> events, bool includeUsage, CancellationToken token)
    {
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        head = head with { Object = "chat.completion.chunk" };
        Task Send(object data) => response.WriteAsync($"data: {JsonSerializer.Serialize(data, Json.Options)}\n\n", token);
        Task SendDelta(AnswerDto delta, string? reason = null) => Send(head with { Choices = [new ChoiceDto(0, null, delta, reason)] });

        try
        {
            await SendDelta(new AnswerDto { Role = "assistant" });
            await response.Body.FlushAsync(token);
            while (await events.WaitToReadAsync(token))
            {
                while (events.TryRead(out var e))
                {
                    await (e switch
                    {
                        PromptProgress p => response.WriteAsync($": prompt {p.Done}/{p.Total}\n\n", token),
                        ReasoningDelta d => SendDelta(new AnswerDto { ReasoningContent = d.Text }),
                        ContentDelta d => SendDelta(new AnswerDto { Content = d.Text }),
                        ToolCallStarted c => SendDelta(new AnswerDto { ToolCalls = [new ToolCallDto(c.Index, c.Id, "function", new FunctionCallDto(c.Name, ""))] }),
                        ToolArgumentsDelta d => SendDelta(new AnswerDto { ToolCalls = [new ToolCallDto(d.Index, null, null, new FunctionCallDto(null, d.Text))] }),
                        Finished f => Finish(f),
                        _ => Task.CompletedTask
                    });
                }
                await response.Body.FlushAsync(token);
            }
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            var (status, code) = e is OperationCanceledException ? (StatusCodes.Status503ServiceUnavailable, "server_stopping") : Classify(e);
            await Send(ApiError.Create(status, code, e.Message));
        }
        await response.WriteAsync("data: [DONE]\n\n", token);

        async Task Finish(Finished f)
        {
            await SendDelta(new AnswerDto(), f.Reason);
            if (includeUsage) await Send(head with { Usage = ToDto(f.Usage) });
        }
    }

    private static UsageDto ToDto(Usage u) =>
        new(u.PromptTokens, u.CompletionTokens, u.PromptTokens + u.CompletionTokens, new PromptDetailsDto(u.CachedTokens), Math.Round(u.TokensPerSecond, 1), u.ContextSize);
}
