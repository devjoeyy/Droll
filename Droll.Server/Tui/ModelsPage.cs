using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using System.Diagnostics;

namespace Droll.Server.Tui;

public class ModelsPage : Page
{
    private readonly Table<ModelInfo> _table;
    private readonly Dictionary<string, FormField[]> _fields = [];
    private const int LabelWidth = 22;
    private const string TestHint = " Press T in the list to try the selected model.";
    private readonly Markdown _testAnswer = new("test-answer", Theme.Markdown) { Indent = 1 };
    private readonly Label _testSummary = new("test-summary", $"fg-{Theme.Accent}") { Text = TestHint };
    private bool _testing;

    private const int MinimumContext = 1024;

    public ModelsPage(TuiContext context) : base(context, "Models")
    {
        _table = new Table<ModelInfo>("models", Theme.Rows, () => context.Library.Models, m => m.Id,
            new("", 1, Marker, m => context.Models.IsLoaded(m.Id) ? "ok" : "warning"),
            new("Model", 0, m => m.Id),
            new("Size", 8, m => Format.Bytes(m.SizeBytes), _ => "hint", Right: true),
            new("", 7, m => m.Id == context.Library.Default?.Id ? "default" : "", _ => "info"))
        {
            Empty = "No models yet. Press 3 to get one, or copy GGUF files into the models folder.",
            OnEnter = Toggle,
            OnKey = OnKey,
        };
        var options = Box("Options", new Form("options", Theme.Rows, Fields, context.NotifyError) { LabelWidth = LabelWidth });
        var about = Box("About", new Facts(LabelWidth - 1, About) { Indent = 1 });
        options.AutoHeight = about.AutoHeight = true;
        var test = Box("Test", new FollowNewContentPanel("test", Theme.ScrollBar) { Spacing = 1, VisibleChildren = { _testAnswer, _testSummary } });
        Root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VisibleChildren = { Box("Installed", _table), new StackPanel { VisibleChildren = { options, about, test } } },
        };
    }

    public override TuiComponent Root { get; }
    public override string Hints => "Enter load/unload · T test · D default · Del delete · Tab options";
    public override void OnShown() => Context.Run(() => Task.Run(Context.Library.Refresh));

    private string Marker(ModelInfo model) => Context.Models.IsLoaded(model.Id) ? "●" : Context.Models.LoadingModel == model.Id ? "◐" : "";

    private void Toggle(ModelInfo model)
    {
        if (Context.Models.IsLoaded(model.Id)) Context.Run(() => Context.Models.UnloadAsync(model.Id));
        else if (Context.Models.LoadingModel == null)
        {
            Context.Notify($"Loading {model.Id}…");
            Context.Run(() => Context.Models.LoadAsync(model.Id, CancellationToken.None));
        }
    }

    private bool OnKey(ConsoleKeyInfo key, ModelInfo model)
    {
        switch (key.Key)
        {
            case ConsoleKey.T: Test(model); return true;
            case ConsoleKey.D: Context.Settings.Update(s => s with { DefaultModel = model.Id }); return true;
            case ConsoleKey.Delete:
                Context.Ask("Delete model", $"{model.Id} takes {Format.Bytes(model.SizeBytes)} on this disk. To use it again, it has to be downloaded again.", "Delete", () => Context.Run(async () =>
                {
                    await Context.Models.UnloadAsync(model.Id);
                    Context.Library.Delete(model);
                    Context.Notify($"Deleted {model.Id}");
                }));
                return true;
            default: return false;
        }
    }

    private FormField[] Fields()
    {
        var model = _table.Selected;
        if (model == null) return [];
        if (_fields.TryGetValue(model.Id, out var known)) return known;
        ModelOptions Get() => Context.Settings.Current.OptionsFor(model.Id);
        void Set(Func<ModelOptions, ModelOptions> change) => Context.Settings.UpdateModel(model.Id, change);
        var layers = model.LayerBytes.Length + 1;
        var fields = new List<FormField>
        {
            FormField.Number("Context", "How many tokens a conversation can have. 0 picks what fits into the GPU memory next to the model. Applies the next time the model is used.",
                () => Get().ContextSize, v => Set(o => o with { ContextSize = v > 0 ? Math.Max(MinimumContext, (int)v) : ModelOptions.AutoContext }), 0, model.MaxContext > 0 ? Math.Max(MinimumContext, model.MaxContext) : 1 << 20, 4096,
                v => v > 0 ? $"{v:0} tokens" : $"automatic, {Context.Models.ContextFor(model)} tokens"),
            FormField.Number("GPU layers", $"-1 picks what fits into the GPU memory, {layers} is everything, 0 uses only the CPU.",
                () => Get().GpuLayers, v => Set(o => o with { GpuLayers = (int)v }), -1, layers, 1, v => v < 0 ? "automatic" : $"{v:0} of {layers}"),
            FormField.Number("Temperature", "0 always picks the most likely word, higher is more creative. Clients can override this.",
                () => Get().Temperature, v => Set(o => o with { Temperature = (float)v }), 0, 2, 0.1),
            FormField.Number("Top P", "Leaves out unlikely words, 1 keeps all of them. Clients can override this.",
                () => Get().TopP, v => Set(o => o with { TopP = (float)v }), 0.05, 1, 0.05),
            FormField.Number("Top K", "Only considers this many words, 0 considers all. Clients can override this.",
                () => Get().TopK, v => Set(o => o with { TopK = (int)v }), 0, 1000, 5),
            FormField.Number("Longest answer", "The most tokens in one answer, including reasoning. Clients can override this.",
                () => Get().MaxOutputTokens, v => Set(o => o with { MaxOutputTokens = (int)v }), 64, 1 << 20, 1024, v => $"{v:0} tokens"),
        };
        if (model.CanThink)
            fields.Insert(2, FormField.Toggle("Reasoning", "Lets the model think before it answers: better, but slower. Clients can override this.", () => Get().Thinking, v => Set(o => o with { Thinking = v })));
        return _fields[model.Id] = [.. fields];
    }

    private void Test(ModelInfo model)
    {
        if (_testing) return;
        _testing = true;
        _testAnswer.Text = "";
        _testSummary.Text = " One moment…";
        Context.Run(async () =>
        {
            try
            {
                var clock = Stopwatch.StartNew();
                var events = await Context.Models.StartAsync(model.Id, "test", options => new ChatRequest
                {
                    Messages = [new ChatMessage("user", "Tell a winter story about a lantern in about 120 words.")],
                    Temperature = options.Temperature,
                    TopP = options.TopP,
                    TopK = options.TopK,
                    MaxTokens = 300,
                }, CancellationToken.None);
                var ready = clock.Elapsed;
                await foreach (var e in events.ReadAllAsync())
                {
                    Context.App.Post(() =>
                    {
                        if (e is ContentDelta d) _testAnswer.Append(_testAnswer.Text.Length == 0 ? d.Text.TrimStart() : d.Text);
                        if (e is Finished f) _testSummary.Text = $" {f.Usage.TokensPerSecond:0.0} tokens/s, ready after {ready.TotalSeconds:0.0}s";
                    });
                }
            }
            finally
            {
                Context.App.Post(() =>
                {
                    _testing = false;
                    if (_testAnswer.Text.Length == 0) _testSummary.Text = TestHint;
                });
            }
        });
    }

    private IEnumerable<Fact> About()
    {
        var model = _table.Selected;
        if (model == null) yield break;
        yield return new("Architecture", model.Architecture + (model.IsMixtureOfExperts ? ", mixture of experts" : ""));
        yield return new("Quantization", model.Quantization.Length > 0 ? model.Quantization : "unknown");
        yield return new("Longest context", model.MaxContext > 0 ? $"{model.MaxContext} tokens" : "unknown");
        yield return new("Folder", Path.GetDirectoryName(model.Path) ?? "", "hint");
        var loaded = Context.Models.Loaded.FirstOrDefault(m => m.Info.Id == model.Id);
        if (loaded != null)
            yield return new("Runs on", $"{loaded.Plan}, context {loaded.ContextSize}", "ok");
        else
        {
            var options = Context.Settings.Current.OptionsFor(model.Id);
            yield return new("Would run on", OffloadPlanner.Plan(model, Context.Models.ContextFor(model), options.GpuLayers, Context.Gpu?.FreeBytes ?? 0).ToString());
        }
    }
}
