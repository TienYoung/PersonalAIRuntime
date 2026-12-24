using System.Security.Cryptography;

namespace VoiceInput;

internal sealed class ArchiveDownloader(HttpClient http, IProgress<string> progress, bool offline)
{
    internal async Task FetchAsync(string url, string path, string hash, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string name = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            if (offline) throw new FileNotFoundException($"Missing cached archive: {name}");
            string partial = path + ".part";
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    progress.Report($"Downloading {name}...");
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromMinutes(30));
                    try
                    {
                        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                        response.EnsureSuccessStatusCode();
                        await using var output = File.Create(partial);
                        await response.Content.CopyToAsync(output, timeout.Token);
                        break;
                    }
                    catch (HttpRequestException error) when (attempt < 3 &&
                        error.StatusCode is null or System.Net.HttpStatusCode.RequestTimeout or
                            System.Net.HttpStatusCode.TooManyRequests or >= System.Net.HttpStatusCode.InternalServerError)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1 << attempt), token);
                    }
                }
                File.Move(partial, path);
            }
            finally { File.Delete(partial); }
        }
        progress.Report($"Verifying {name}...");
        byte[] actual;
        await using (var input = File.OpenRead(path))
            actual = await SHA256.HashDataAsync(input, token);
        if (!Convert.ToHexString(actual).Equals(hash, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidDataException($"SHA-256 mismatch: {name}. Retry setup.");
        }
    }
}
