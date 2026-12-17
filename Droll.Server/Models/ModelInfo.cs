using System.Globalization;
using System.Text.RegularExpressions;

namespace Droll.Server.Models;

public partial record ModelInfo
{
    public required string Id { get; init; }
    public required string Path { get; init; }
    public required string[] Files { get; init; }
    public long SizeBytes { get; init; }
    public string Architecture { get; init; } = "";
    public string Quantization { get; init; } = "";
    public int MaxContext { get; init; }
    public bool CanThink { get; init; }
    public long[] LayerBytes { get; init; } = [];
    public long[] LayerExpertBytes { get; init; } = [];
    public long OutputBytes { get; init; }
    public long CacheBytesPerToken { get; init; }

    public bool IsMixtureOfExperts => LayerExpertBytes.Any(b => b > 0);

    public static ModelInfo Read(string id, string[] files)
    {
        var parts = files.Select(GgufFile.Read).ToList();
        var header = parts[0];
        var architecture = header.Get("general.architecture", "");
        if (architecture.Length == 0) throw new InvalidDataException("The file does not say which architecture it is for.");
        long Arch(string key, long defaultValue) => header.Get($"{architecture}.{key}", defaultValue);

        var layers = (int)Arch("block_count", 0);
        var layerBytes = new long[layers];
        var expertBytes = new long[layers];
        long outputBytes = 0, embeddingBytes = 0;
        foreach (var (name, bytes) in parts.SelectMany(p => p.TensorBytes))
        {
            var match = LayerTensor().Match(name);
            var layer = match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            if (layer >= 0 && layer < layers)
            {
                layerBytes[layer] += bytes;
                if (name.Contains("_exps")) expertBytes[layer] += bytes;
            }
            else if (name.StartsWith("token_embd")) embeddingBytes += bytes;
            else outputBytes += bytes;
        }
        if (outputBytes < embeddingBytes / 4) outputBytes += embeddingBytes;

        var embedding = Arch("embedding_length", 0);
        var heads = Math.Max(1, Arch("attention.head_count", 1));
        var cacheHeads = Arch("attention.head_count_kv", heads);
        var keyLength = Arch("attention.key_length", embedding / heads);
        var valueLength = Arch("attention.value_length", embedding / heads);
        var cacheLayers = layers / Math.Max(1, Arch("full_attention_interval", 1));

        return new ModelInfo
        {
            Id = id,
            Path = files[0],
            Files = files,
            SizeBytes = files.Sum(f => new FileInfo(f).Length),
            Architecture = architecture,
            Quantization = QuantizationOf(id),
            MaxContext = (int)Math.Min(int.MaxValue, Arch("context_length", 0)),
            CanThink = TemplateStartsThinking(header.Get("tokenizer.chat_template", "")),
            LayerBytes = layerBytes,
            LayerExpertBytes = expertBytes,
            OutputBytes = outputBytes,
            CacheBytesPerToken = cacheLayers * cacheHeads * (keyLength + valueLength) * 2,
        };
    }

    private static bool TemplateStartsThinking(string template)
    {
        var answerStart = template.LastIndexOf("add_generation_prompt", StringComparison.Ordinal);
        return answerStart >= 0 && template.IndexOf("<think>", answerStart, StringComparison.Ordinal) >= 0;
    }

    public static string QuantizationOf(string fileName)
    {
        var match = Quant().Match(fileName);
        return match.Success ? match.Value.ToUpperInvariant() : "";
    }

    [GeneratedRegex(@"^blk\.(\d+)\.")]
    private static partial Regex LayerTensor();
    [GeneratedRegex(@"(?<=^|[-._])(UD-)?(I?Q\d+(_[A-Z0-9]+)*|BF16|F16|F32|TQ\d+_\d+)(?=$|[-.])", RegexOptions.IgnoreCase)]
    private static partial Regex Quant();
}
