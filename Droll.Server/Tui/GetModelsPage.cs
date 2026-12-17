using Droll.Server.Inference;
using Droll.Server.Models;

namespace Droll.Server.Tui;

public class GetModelsPage : Page
{
    private record Result(string Repository, string Detail, string Size);

    private static readonly Result[] Picks =
    [
        new("unsloth/Qwen3.5-2B-GGUF", "tiny, for old laptops", "2B"),
        new("unsloth/Qwen3.5-4B-GGUF", "fast, good with tools", "4B"),
        new("unsloth/Qwen3.5-9B-GGUF", "smarter, for 8 GB GPUs", "9B"),
        new("unsloth/Qwen3-Coder-30B-A3B-Instruct-GGUF", "coder, shares GPU and CPU", "30B"),
        new("unsloth/Qwen3.6-35B-A3B-GGUF", "strong, shares GPU and CPU", "35B"),
        new("unsloth/Qwen3.8-27B-GGUF", "strongest, for 24 GB GPUs", "27B"),
    ];

    private const string NoModel = "Press Enter on a model to see its files.";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private readonly SingleLineTextBox _searchBox;
    private readonly Table<Result> _results;
    private readonly Table<HubVariant> _variantTable;
    private volatile IReadOnlyList<Result> _found = Picks;
    private volatile IReadOnlyList<HubVariant> _variants = [];
    private volatile int _search;
    private volatile int _lookup;

    public GetModelsPage(TuiContext context) : base(context, "Get models")
    {
        _searchBox = new SingleLineTextBox("search", Theme.Input) { Placeholder = "Search Hugging Face for GGUF models, empty shows our picks", OnSubmitted = Search };
        _results = new Table<Result>("results", Theme.Rows, () => _found, r => r.Repository,
            new("Model", 0, r => r.Repository), new("", 26, r => r.Detail, _ => "hint"), new("Size", 6, r => r.Size, _ => "info", Right: true))
        {
            Empty = "Nothing found.",
            OnEnter = ShowVariants,
        };
        _variantTable = new Table<HubVariant>("variants", Theme.Rows, () => _variants, v => v.Name,
            new("Version", 0, v => v.Quantization.Length > 0 ? v.Quantization : v.Name),
            new("Size", 8, v => Format.Bytes(v.Size), _ => "hint", Right: true),
            new("Runs on", 9, v => Describe(Fit(v)), v => Fit(v) switch { MemoryFit.Gpu => "ok", MemoryFit.TooLarge => "error", _ => "warning" }))
        {
            Empty = NoModel,
            OnEnter = v =>
            {
                context.Downloads.Enqueue(v);
                context.Notify($"Downloading {v.Name}");
            },
        };
        var downloads = new Table<Download>("downloads", Theme.Rows, () => context.Downloads.Snapshot(), d => d,
            new("Download", 0, d => d.Variant.Name),
            new("", 24, Progress, d => d.State switch { DownloadState.Done => "ok", DownloadState.Failed => "error", _ => "warning" }),
            new("", 30, Status, _ => "hint"))
        {
            Empty = "Downloads show up here. They continue where they stopped when something interrupts them.",
            OnEnter = d => { if (!d.Active && d.State != DownloadState.Done) context.Downloads.Enqueue(d.Variant); },
            OnKey = (key, d) =>
            {
                if (key.Key != ConsoleKey.X) return false;
                context.Downloads.Cancel(d);
                return true;
            },
        };
        var (search, models, files, downloadBox) = (Box("Search", _searchBox), Box("Models", _results), Box("Files", _variantTable), Box("Downloads", downloads));
        search.AutoHeight = true;
        (models.PWidth, files.PWidth, downloadBox.PHeight) = (62, 38, 25);
        Root = new StackPanel
        {
            VisibleChildren = { search, new StackPanel { Orientation = Orientation.Horizontal, PHeight = 75, VisibleChildren = { models, files } }, downloadBox },
        };
    }

    public override TuiComponent Root { get; }
    public override string Hints => "S search · Enter show files / download · X cancel download · Tab next box";

    public override void OnShown() => Context.App.VisualTree.Focus(_results);

    public override bool OnKey(ConsoleKeyInfo key)
    {
        if (key.Key is not (ConsoleKey.S or ConsoleKey.Escape)) return false;
        Context.App.VisualTree.Focus(key.Key == ConsoleKey.S ? _searchBox : _results);
        return true;
    }

    private MemoryFit Fit(HubVariant variant) =>
        OffloadPlanner.Guess(variant.Size, Context.Gpu?.TotalBytes ?? 0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    private static HubVariant? Recommend(IReadOnlyList<HubVariant> variants) =>
        new[] { "Q4_K_M", "UD-Q4_K_M", "UD-Q4_K_XL", "Q4_K_S", "Q4_0", "Q8_0" }
            .Select(q => variants.FirstOrDefault(v => v.Quantization == q)).FirstOrDefault(v => v != null);

    private static string Describe(MemoryFit fit) => fit switch
    {
        MemoryFit.Gpu => "GPU",
        MemoryFit.Shared => "GPU + CPU",
        MemoryFit.Cpu => "CPU",
        _ => "too large"
    };

    private static string Progress(Download d)
    {
        const int Width = 18;
        if (d.State is DownloadState.Done) return "done";
        if (d.State is DownloadState.Failed) return "failed";
        var filled = (int)(d.Progress * Width);
        return $"{new string('━', filled)}{new string('┄', Width - filled)} {Math.Floor(d.Progress * 100),3}%";
    }

    private static string Speed(Download d)
    {
        var speed = $"{Format.Bytes(d.BytesPerSecond)}/s";
        var remaining = d.Remaining;
        return remaining != null ? $"{speed}, {Format.Duration(remaining.Value)} left" : speed;
    }

    private static string Status(Download d) => d.State switch
    {
        DownloadState.Downloading => Speed(d),
        DownloadState.Verifying => "checking the file",
        DownloadState.Queued => "waiting",
        DownloadState.Cancelled => "stopped, Enter continues",
        DownloadState.Failed => d.Error,
        _ => Format.Bytes(d.Variant.Size)
    };

    private void Search(string query)
    {
        query = query.ReplaceLineEndings(" ").Trim();
        var search = ++_search;
        _lookup++;
        _variants = [];
        _variantTable.Empty = NoModel;
        Context.App.VisualTree.Focus(_results);
        if (query.Length == 0)
        {
            _found = Picks;
            return;
        }
        _results.Empty = "Searching…";
        _found = [];
        Context.Run(async () =>
        {
            var message = "Nothing found.";
            try
            {
                using var limit = new CancellationTokenSource(Patience);
                var repositories = await Context.Hub.SearchAsync(query, limit.Token);
                if (search == _search)
                    _found = [.. repositories.Select(r => new Result(r.Id, $"{Format.Count(r.Downloads)} downloads{(r.Gated ? ", gated" : "")}", r.Parameters > 0 ? Format.Count(r.Parameters) : ""))];
            }
            catch (Exception e)
            {
                message = e.Message;
            }
            if (search == _search) _results.Empty = message;
        });
    }

    private void ShowVariants(Result result)
    {
        var lookup = ++_lookup;
        _variants = [];
        _variantTable.Empty = "Looking…";
        Context.App.VisualTree.Focus(_variantTable);
        Context.Run(async () =>
        {
            var message = "There are no GGUF files in this repository.";
            IReadOnlyList<HubVariant> variants = [];
            try
            {
                using var limit = new CancellationTokenSource(Patience);
                variants = await Context.Hub.ListVariantsAsync(result.Repository, limit.Token);
            }
            catch (Exception e)
            {
                message = e.Message;
            }
            if (lookup != _lookup) return;
            _variantTable.Empty = message;
            var recommended = Recommend(variants);
            if (recommended != null) _variantTable.SelectKey(recommended.Name);
            _variants = variants;
        });
    }
}
