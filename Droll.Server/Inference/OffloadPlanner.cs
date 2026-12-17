using Droll.Server.Configuration;
using Droll.Server.Models;

namespace Droll.Server.Inference;

public record OffloadPlan(int GpuLayers, int CpuExpertLayers, int TotalLayers)
{
    public static OffloadPlan CpuOnly(int totalLayers) => new(0, 0, totalLayers);

    private int LayersWithoutOutput => TotalLayers - 1;

    public override string ToString() =>
        GpuLayers == 0 ? "CPU"
        : CpuExpertLayers > 0 ? $"GPU {LayersWithoutOutput - CpuExpertLayers}/{LayersWithoutOutput} layers, {CpuExpertLayers} split GPU+CPU"
        : GpuLayers >= TotalLayers ? "GPU"
        : $"GPU {GpuLayers}/{TotalLayers} layers";
}

public enum MemoryFit { Gpu, Shared, Cpu, TooLarge }

public static class OffloadPlanner
{
    private const long Reserve = 512L << 20;
    private const double UsableShare = 0.92;

    public const int SmallestContext = 16 * 1024;
    private const int SmallestContextWithExperts = 32 * 1024;
    private const int LargestContext = 128 * 1024;
    private const int ContextStep = 4096;
    private const long ContextReserve = 1536L << 20;

    public static int ContextSize(ModelInfo model, ModelOptions options, long freeGpuBytes)
    {
        var longest = model.MaxContext > 0 ? model.MaxContext : int.MaxValue;
        if (options.ContextSize != ModelOptions.AutoContext) return Math.Min(options.ContextSize, longest);
        if (model.MaxContext > 0)
        {
            for (var size = Math.Min(LargestContext, longest); size > SmallestContext; size -= ContextStep)
                if (FitsGpu(model, options, size, freeGpuBytes)) return size;
        }
        return Math.Min(SmallestContext, longest);
    }

    private static bool FitsGpu(ModelInfo model, ModelOptions options, int contextSize, long freeGpuBytes)
    {
        var layers = model.LayerBytes.Length + 1;
        if (options.GpuLayers != ModelOptions.AutoGpuLayers && options.GpuLayers < layers) return false;
        var plan = Plan(model, contextSize, ModelOptions.AutoGpuLayers, freeGpuBytes - ContextReserve);
        return plan.GpuLayers == layers && (plan.CpuExpertLayers == 0 || contextSize <= SmallestContextWithExperts);
    }

    public static OffloadPlan Plan(ModelInfo model, int contextSize, int requestedLayers, long freeGpuBytes)
    {
        var layers = model.LayerBytes.Length;
        var total = layers + 1;
        if (requestedLayers >= 0) return new(Math.Min(requestedLayers, total), 0, total);

        var budget = (long)(freeGpuBytes * UsableShare) - Reserve - model.OutputBytes;
        if (budget <= 0 || layers == 0) return OffloadPlan.CpuOnly(total);
        var cachePerLayer = model.CacheBytesPerToken * contextSize / layers;

        var needed = model.LayerBytes.Sum() + cachePerLayer * layers;
        for (var cpuExperts = 0; cpuExperts <= layers; cpuExperts++)
        {
            if (needed <= budget) return new(total, cpuExperts, total);
            if (!model.IsMixtureOfExperts) break;
            if (cpuExperts < layers) needed -= model.LayerExpertBytes[cpuExperts];
        }

        var fitting = 0;
        for (var i = layers - 1; i >= 0; i--)
        {
            budget -= model.LayerBytes[i] + cachePerLayer;
            if (budget < 0) break;
            fitting++;
        }
        return fitting == 0 ? OffloadPlan.CpuOnly(total) : new(fitting + 1, 0, total);
    }

    public static MemoryFit Guess(long modelBytes, long gpuBytes, long systemBytes)
    {
        var needed = modelBytes * 1.15 + Reserve;
        if (needed <= gpuBytes * UsableShare) return MemoryFit.Gpu;
        if (needed > systemBytes * 0.8 + gpuBytes * UsableShare) return MemoryFit.TooLarge;
        return gpuBytes > 0 ? MemoryFit.Shared : MemoryFit.Cpu;
    }
}
