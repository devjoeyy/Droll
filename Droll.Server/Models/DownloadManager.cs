using Droll.Server.Configuration;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;

namespace Droll.Server.Models;

public enum DownloadState { Queued, Downloading, Verifying, Done, Failed, Cancelled }

public class Download(HubVariant variant)
{
    private long _bytes;
    internal CancellationTokenSource Cancellation { get; } = new();

    public HubVariant Variant { get; } = variant;
    public DownloadState State { get; internal set; }
    public string Error { get; internal set; } = "";
    public long Bytes { get => Interlocked.Read(ref _bytes); internal set => Interlocked.Exchange(ref _bytes, value); }
    public double BytesPerSecond { get; internal set; }
    public bool Active => State is DownloadState.Queued or DownloadState.Downloading or DownloadState.Verifying;
    public double Progress => Variant.Size == 0 ? 0 : Math.Min(1, (double)Bytes / Variant.Size);
    public TimeSpan? Remaining => State == DownloadState.Downloading && BytesPerSecond > 1 ? TimeSpan.FromSeconds((Variant.Size - Bytes) / BytesPerSecond) : null;
}

public class DownloadManager(HuggingFaceClient hub, SettingsStore settings, ModelLibrary library, ServerLog log)
{
    private const int MaxAttempts = 5;
    private readonly object _lock = new();
    private readonly List<Download> _downloads = [];
    private readonly SemaphoreSlim _turn = new(1);

    public List<Download> Snapshot()
    {
        lock (_lock) return [.. _downloads];
    }

    public Download Enqueue(HubVariant variant)
    {
        Download download;
        lock (_lock)
        {
            var existing = _downloads.FirstOrDefault(d => d.Variant.Repository == variant.Repository && d.Variant.Name == variant.Name);
            if (existing is { Active: true }) return existing;
            if (existing != null) _downloads.Remove(existing);
            _downloads.Add(download = new Download(variant));
        }
        _ = Task.Run(() => RunAsync(download));
        return download;
    }

    public void Cancel(Download download) => download.Cancellation.Cancel();

    public void CancelAll() => Snapshot().ForEach(Cancel);

    public static string LocalPath(string modelsDirectory, string repository, string file)
    {
        if (!HuggingFaceClient.RepositoryName().IsMatch(repository) || repository.Split('/').Any(p => p.Trim('.').Length == 0))
            throw new ArgumentException($"'{repository}' is not a repository name.");
        var name = Path.GetFileName(file);
        if (name.Trim('.').Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException($"'{file}' is not a file name.");
        return Path.Combine([modelsDirectory, .. repository.Split('/'), name]);
    }

    private async Task RunAsync(Download download)
    {
        var name = download.Variant.Name;
        var token = download.Cancellation.Token;
        try
        {
            await _turn.WaitAsync(token);
            try
            {
                log.Info("download", $"Downloading {name} ({Format.Bytes(download.Variant.Size)})");
                CheckDiskSpace(download.Variant);
                long finished = 0;
                foreach (var file in download.Variant.Files)
                {
                    await DownloadFileAsync(download, file, finished, token);
                    finished += file.Size;
                    download.Bytes = finished;
                }
            }
            finally
            {
                _turn.Release();
            }
            library.Refresh();
            download.State = DownloadState.Done;
            log.Info("download", $"{name} is ready");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            download.State = DownloadState.Cancelled;
            log.Info("download", $"{name} was cancelled, downloading it again continues from here");
        }
        catch (Exception e)
        {
            download.Error = e.Message;
            download.State = DownloadState.Failed;
            log.Error("download", name, e);
        }
    }

    private void CheckDiskSpace(HubVariant variant)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(settings.ModelsDirectory));
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return;
        long present = 0;
        foreach (var file in variant.Files)
        {
            var path = LocalPath(settings.ModelsDirectory, variant.Repository, file.Path);
            var done = new FileInfo(path);
            var part = new FileInfo(path + ".part");
            if (done.Exists) present += done.Length;
            else if (part.Exists) present += part.Length;
        }
        var needed = variant.Size - present;
        var free = new DriveInfo(root).AvailableFreeSpace;
        if (needed > free) throw new IOException($"Not enough disk space: {Format.Bytes(needed)} needed, {Format.Bytes(free)} free on {root}");
    }

    private async Task DownloadFileAsync(Download download, HubFile file, long before, CancellationToken token)
    {
        var path = LocalPath(settings.ModelsDirectory, download.Variant.Repository, file.Path);
        if (File.Exists(path) && new FileInfo(path).Length == file.Size) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var partial = path + ".part";

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ReceiveAsync(download, file, partial, before, token);
                break;
            }
            catch (Exception e) when (attempt < MaxAttempts && !token.IsCancellationRequested && IsTransient(e))
            {
                log.Warn("download", $"{download.Variant.Name} was interrupted ({e.Message}), continuing");
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), token);
            }
        }

        if (file.Sha256 != null)
        {
            download.State = DownloadState.Verifying;
            await using (var stream = File.OpenRead(partial))
            {
                if (!Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    await stream.DisposeAsync();
                    File.Delete(partial);
                    throw new InvalidDataException("The downloaded file is damaged, please download it again.");
                }
            }
        }
        File.Move(partial, path, overwrite: true);
    }

    private static bool IsTransient(HttpStatusCode status) =>
        (int)status >= 500 || status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests;

    private static bool IsTransient(Exception e) => e switch
    {
        HttpRequestException answer when answer.StatusCode != null => IsTransient(answer.StatusCode.Value),
        HttpRequestException or HttpIOException or TimeoutException or TaskCanceledException => true,
        IOException { InnerException: System.Net.Sockets.SocketException } => true,
        _ => false
    };

    private async Task ReceiveAsync(Download download, HubFile file, string partial, long before, CancellationToken token)
    {
        await using var output = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 1 << 20);
        if (output.Length > file.Size) output.SetLength(0);
        output.Seek(0, SeekOrigin.End);
        download.State = DownloadState.Downloading;
        download.Bytes = before + output.Length;
        if (output.Length == file.Size) return;

        using var response = await hub.OpenAsync(download.Variant.Repository, file.Path, output.Length, token);
        if (output.Length > 0 && response.StatusCode != HttpStatusCode.PartialContent) output.SetLength(0);
        await using var input = await response.Content.ReadAsStreamAsync(token);

        var buffer = new byte[1 << 18];
        var clock = Stopwatch.StartNew();
        long measured = 0;
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            var read = await input.ReadAsync(buffer, stall.Token);
            if (read == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            download.Bytes = before + output.Position;
            measured += read;
            if (clock.ElapsedMilliseconds < 500) continue;
            var speed = measured / clock.Elapsed.TotalSeconds;
            download.BytesPerSecond = download.BytesPerSecond == 0 ? speed : download.BytesPerSecond * 0.7 + speed * 0.3;
            measured = 0;
            clock.Restart();
        }
        if (output.Position != file.Size) throw new HttpRequestException($"the connection closed after {Format.Bytes(output.Position)}");
    }
}
