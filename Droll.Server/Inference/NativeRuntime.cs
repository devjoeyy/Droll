using LLama.Native;
using System.Runtime.InteropServices;
using System.Text;

namespace Droll.Server.Inference;

public record GpuStatus(string Name, long FreeBytes, long TotalBytes)
{
    public long UsedBytes => TotalBytes - FreeBytes;
}

public static class NativeRuntime
{
    private static readonly StringBuilder LogLine = new();
    private static string _lastError = "";

    public static bool GpuLost { get; private set; }

    // Has to run before anything else touches llama.cpp
    public static void Initialize(bool useGpu, ServerLog log)
    {
        NativeLibraryConfig.All
            .WithCuda(false)
            .WithVulkan(useGpu)
            .WithAutoFallback(true)
            .WithLogCallback((level, text) => Log(log, level, text));
        NativeApi.llama_empty_call();
        var gpu = Gpu();
        log.Info("llama", gpu != null ? $"Using {gpu.Name}" : "No GPU in use, models run on the CPU");
    }

    public static string TakeLastError()
    {
        lock (LogLine)
        {
            var error = _lastError;
            _lastError = "";
            return error;
        }
    }

    public static GpuStatus? Gpu()
    {
        GpuStatus? integrated = null;
        for (nuint i = 0; i < NativeApi.ggml_backend_dev_count(); i++)
        {
            var device = NativeApi.ggml_backend_dev_get(i);
            var type = ggml_backend_dev_type(device);
            if (type is not (DeviceType.Gpu or DeviceType.IntegratedGpu)) continue;
            ggml_backend_dev_memory(device, out var free, out var total);
            var status = new GpuStatus(Marshal.PtrToStringUTF8(ggml_backend_dev_description(device)) ?? "GPU", (long)free, (long)total);
            if (type == DeviceType.Gpu) return status;
            integrated ??= status;
        }
        return integrated;
    }

    // Sampling with a grammar that does not parse crashes the process, so every grammar is tried here first
    public static bool IsValidGrammar(SafeLlamaModelHandle model, string gbnf)
    {
        var sampler = llama_sampler_init_grammar(llama_model_get_vocab(model), gbnf, "root");
        if (sampler == 0) return false;
        llama_sampler_free(sampler);
        return true;
    }

    private static void Log(ServerLog log, LLamaLogLevel level, string text)
    {
        string line;
        lock (LogLine)
        {
            LogLine.Append(text);
            if (!text.EndsWith('\n')) return;
            line = LogLine.ToString().Trim();
            LogLine.Clear();
            if (line.Contains("ErrorDeviceLost")) GpuLost = true;
            if (level == LLamaLogLevel.Error && line.Length > 0 && !line.EndsWith("failed to load model")) _lastError = line;
        }
        if (level is LLamaLogLevel.Error or LLamaLogLevel.Warning) log.Write(LogLevel.Debug, "llama", line);
    }

    private enum DeviceType { Cpu, Gpu, IntegratedGpu, Accelerator }

    [DllImport("ggml-base", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ggml_backend_dev_memory(nint device, out nuint free, out nuint total);
    [DllImport("ggml-base", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ggml_backend_dev_description(nint device);
    [DllImport("ggml-base", CallingConvention = CallingConvention.Cdecl)]
    private static extern DeviceType ggml_backend_dev_type(nint device);
    [DllImport("llama", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint llama_model_get_vocab(SafeLlamaModelHandle model);
    [DllImport("llama", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint llama_sampler_init_grammar(nint vocab, [MarshalAs(UnmanagedType.LPUTF8Str)] string grammar, [MarshalAs(UnmanagedType.LPUTF8Str)] string root);
    [DllImport("llama", CallingConvention = CallingConvention.Cdecl)]
    private static extern void llama_sampler_free(nint sampler);
}
