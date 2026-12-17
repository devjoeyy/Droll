using Droll.Server;
using Droll.Server.Configuration;
using Droll.Server.Models;
using System.Net;
using System.Security.Cryptography;

namespace Droll.Tests;

public class ModelLibraryTests
{
    private readonly SettingsStore _settings = new(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N")));

    [Fact]
    public void Variants_are_grouped_and_companions_left_out()
    {
        var variants = HuggingFaceClient.GroupVariants("owner/repo",
        [
            new("README.md", 1, null), new("mmproj-F16.gguf", 5, null), new("MTP/mtp-Model-Q4_K_M.gguf", 5, null),
            new("Model-UD-Q4_K_M.gguf", 40, null), new("BF16/Model-BF16-00002-of-00002.gguf", 60, null), new("BF16/Model-BF16-00001-of-00002.gguf", 50, null),
        ]);
        Assert.Equal(["Model-UD-Q4_K_M", "Model-BF16"], variants.Select(v => v.Name));
        Assert.Equal(["UD-Q4_K_M", "BF16"], variants.Select(v => v.Quantization));
        Assert.Equal(110, variants[1].Size);
        Assert.EndsWith("00001-of-00002.gguf", variants[1].Files[0].Path);
    }

    [Theory]
    [InlineData("../..", "x.gguf")]
    [InlineData("owner/..", "x.gguf")]
    [InlineData("owner/repo", "..")]
    [InlineData("owner", "x.gguf")]
    public void Downloads_cannot_leave_the_models_folder(string repository, string file)
    {
        var root = Path.GetFullPath("models");
        string path;
        try { path = Path.GetFullPath(DownloadManager.LocalPath(root, repository, file)); }
        catch (ArgumentException) { return; }
        Assert.Fail(path);
    }

    [Fact]
    public void Damaged_files_are_skipped()
    {
        Directory.CreateDirectory(_settings.ModelsDirectory);
        File.WriteAllText(Path.Combine(_settings.ModelsDirectory, "text.gguf"), "not a model");
        File.WriteAllBytes(Path.Combine(_settings.ModelsDirectory, "cut.gguf"), [0x47, 0x47, 0x55, 0x46, 3, 0, 0, 0, 255, 255, 0, 0, 0, 0, 0, 0, 255, 255, 0, 0, 0, 0, 0, 0]);
        var library = new ModelLibrary(_settings, new ServerLog(_settings.DataDirectory));
        library.Refresh();
        Assert.Empty(library.Models);
    }

    private class Hub(byte[] file) : HttpMessageHandler
    {
        public List<long> Offsets { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var offset = request.Headers.Range?.Ranges.Single().From ?? 0;
            Offsets.Add(offset);
            var rest = file.AsSpan((int)offset).ToArray();
            if (Offsets.Count == 1) rest = rest[..(rest.Length / 2)];
            return Task.FromResult(new HttpResponseMessage(offset > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(rest) });
        }
    }

    private async Task<(Download, Hub)> DownloadAsync(byte[] file, string hash)
    {
        var hub = new Hub(file);
        var log = new ServerLog(_settings.DataDirectory);
        var manager = new DownloadManager(new HuggingFaceClient(new HttpClient(hub), _settings), _settings, new ModelLibrary(_settings, log), log);
        var download = manager.Enqueue(new HubVariant("owner/repo", "model", [new HubFile("sub/model.gguf", file.Length, hash)]));
        for (var i = 0; i < 200 && download.Active; i++) await Task.Delay(50);
        return (download, hub);
    }

    [Fact]
    public async Task Interrupted_downloads_continue()
    {
        var file = RandomNumberGenerator.GetBytes(1_000_000);
        var (download, hub) = await DownloadAsync(file, Convert.ToHexString(SHA256.HashData(file)));
        Assert.Equal(DownloadState.Done, download.State);
        Assert.Equal([0, 500_000], hub.Offsets);
        Assert.Equal(file, File.ReadAllBytes(Path.Combine(_settings.ModelsDirectory, "owner", "repo", "model.gguf")));
    }

    [Fact]
    public async Task Damaged_downloads_are_thrown_away()
    {
        var (download, _) = await DownloadAsync(new byte[1000], new string('0', 64));
        Assert.Equal(DownloadState.Failed, download.State);
        Assert.Empty(Directory.GetFiles(_settings.ModelsDirectory, "*", SearchOption.AllDirectories));
    }
}
