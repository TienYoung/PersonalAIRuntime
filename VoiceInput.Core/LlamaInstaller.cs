using System.IO.Compression;

namespace VoiceInput;

internal static class LlamaInstaller
{
    private const string Release = "b13681";
    private static readonly (string Name, string Hash)[] Archives =
    [
        ($"llama-{Release}-bin-win-cuda-13.5-x64.zip",
         "c4383b2ed45c46bee11f18c73e1c115a832b2da280e70c3e2d894dc15c45f3a1"),
        ("cudart-llama-bin-win-cuda-13.5-x64.zip",
         "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba")
    ];

    private static readonly string[] Required =
        ["llama-server.exe", "ggml-cuda.dll", "cudart64_13.dll", "cublas64_13.dll", "cublasLt64_13.dll"];

    internal static string Binary(string root) => Path.Combine(root, $"llama-{Release}", "llama-server.exe");

    private static bool Complete(string directory) =>
        Required.All(name => File.Exists(Path.Combine(directory, name)));

    internal delegate Task FetchArchive(string url, string path, string hash, CancellationToken token);

    internal static async Task InstallAsync(string root, FetchArchive fetch, CancellationToken token)
    {
        string target = Path.GetDirectoryName(Binary(root))!;
        if (Complete(target)) return;
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            throw new InvalidOperationException($"Incomplete installation. Move {target} aside and retry.");

        string temp = Directory.CreateDirectory(Path.Combine(root, $"llama-{Guid.NewGuid():N}")).FullName;
        try
        {
            string stage = Path.Combine(temp, "unpacked");
            foreach (var (name, hash) in Archives)
            {
                string path = Path.Combine(temp, name);
                await fetch($"https://github.com/ggml-org/llama.cpp/releases/download/{Release}/{name}",
                    path, hash, token);
                await ZipFile.ExtractToDirectoryAsync(path, stage, overwriteFiles: true, cancellationToken: token);
            }
            token.ThrowIfCancellationRequested();
            if (!Complete(stage)) throw new InvalidDataException("Unexpected llama.cpp archive layout.");
            if (Directory.Exists(target)) Directory.Delete(target);
            Directory.Move(stage, target);
        }
        finally { Directory.Delete(temp, recursive: true); }
    }
}
