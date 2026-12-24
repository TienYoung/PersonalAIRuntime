using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace VoiceInput.Tests;

[TestClass]
public sealed class InstallerTests
{
    private readonly string root = Directory.CreateTempSubdirectory().FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(root, recursive: true);

    [TestMethod]
    public void DictionaryIsInitializedOnce()
    {
        string local = Path.Combine(root, "dictionary.local.json");
        File.WriteAllText(Path.Combine(root, "dictionary.example.json"), "{}");
        BackendSetup.InitializeDictionary(root);
        Assert.AreEqual("{}", File.ReadAllText(local));
        File.WriteAllText(local, """{"term":"alias"}""");
        BackendSetup.InitializeDictionary(root);
        Assert.AreEqual("""{"term":"alias"}""", File.ReadAllText(local));
    }

    [TestMethod]
    public async Task InstallsBothArchivesAndReusesCompleteDirectory()
    {
        int calls = 0;
        Task Fetch(string url, string path, string hash, CancellationToken token)
        {
            calls++;
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            string[] files = Path.GetFileName(path).StartsWith("cudart-", StringComparison.Ordinal)
                ? ["cudart64_13.dll", "cublas64_13.dll", "cublasLt64_13.dll"]
                : ["llama-server.exe", "ggml-cuda.dll"];
            foreach (string name in files) zip.CreateEntry(name);
            return Task.CompletedTask;
        }

        await LlamaInstaller.InstallAsync(root, Fetch, default);
        await LlamaInstaller.InstallAsync(root, Fetch, default);
        Assert.AreEqual(2, calls);
        Assert.IsTrue(File.Exists(LlamaInstaller.Binary(root)));
        Assert.AreEqual(1, Directory.GetFileSystemEntries(root).Length);
    }

    [TestMethod]
    public async Task CancellationDiscardsStagedFiles()
    {
        using var source = new CancellationTokenSource();
        Task Fetch(string url, string path, string hash, CancellationToken token)
        {
            File.WriteAllText(path, "partial");
            source.Cancel();
            return Task.FromCanceled(token);
        }
        await Assert.ThrowsAsync<OperationCanceledException>(() => LlamaInstaller.InstallAsync(root, Fetch, source.Token));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(root).Length);
    }

    [TestMethod]
    public async Task IncompleteArchiveIsDiscardedAndExistingFilesArePreserved()
    {
        Task Fetch(string url, string path, string hash, CancellationToken token)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            zip.CreateEntry("unexpected.txt");
            return Task.CompletedTask;
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => LlamaInstaller.InstallAsync(root, Fetch, default));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(root).Length);
        string binary = LlamaInstaller.Binary(root);
        Directory.CreateDirectory(Path.GetDirectoryName(binary)!);
        File.WriteAllText(binary, "existing");
        await Assert.ThrowsAsync<InvalidOperationException>(() => LlamaInstaller.InstallAsync(root, Fetch, default));
        Assert.AreEqual("existing", File.ReadAllText(binary));
    }

    private sealed class Handler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2]) });
        }
    }

    [TestMethod]
    public async Task OfflineNeverDownloadsAndBadHashLeavesNoFiles()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var offline = new ArchiveDownloader(http, new Progress<string>(), true);
        var online = new ArchiveDownloader(http, new Progress<string>(), false);
        await Assert.ThrowsAsync<FileNotFoundException>(() => LlamaInstaller.InstallAsync(root, offline.FetchAsync, default));
        Assert.AreEqual(0, handler.Calls);
        await Assert.ThrowsAsync<InvalidDataException>(() => LlamaInstaller.InstallAsync(root, online.FetchAsync, default));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(root).Length);
        string file = Path.Combine(root, "cached.zip");
        string hash = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2 }));
        await online.FetchAsync("https://example.org/archive.zip", file, hash, default);
        await offline.FetchAsync("https://example.org/archive.zip", file, hash, default);
        Assert.AreEqual(2, handler.Calls);
    }
}
