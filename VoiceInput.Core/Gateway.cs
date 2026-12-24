using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace VoiceInput;

public sealed class Gateway : IDisposable
{
    private readonly HttpClient http;

    public Gateway() : this(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { }

    internal Gateway(HttpMessageHandler handler)
    {
        http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:8765/"),
            Timeout = TimeSpan.FromSeconds(90)
        };
    }
    private record Health(bool Ready, string Model, bool Editor);
    public bool EditorReady { get; private set; }
    public record Transcript(string Text, string? Mode,
        [property: JsonPropertyName("raw_text")] string? RawText);
    public record Activity(bool Active,
        [property: JsonPropertyName("remote_active")] bool RemoteActive,
        [property: JsonPropertyName("remote_recent")] bool RemoteRecent);

    public async Task<bool> Ready(CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(1500);
        try
        {
            var health = await http.GetFromJsonAsync<Health>("health", timeout.Token);
            EditorReady = health?.Editor == true;
            return health is { Ready: true, Model: "Qwen/Qwen3-ASR-1.7B" };
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            token.ThrowIfCancellationRequested();
            EditorReady = false;
            return false;
        }
    }

    internal async Task<Transcript> Recognize(byte[] wav, string mode, string context, CancellationToken token = default)
    {
        using var body = new MultipartFormDataContent();
        body.Add(new ByteArrayContent(wav), "file", "speech.wav");
        body.Add(new StringContent("zh"), "language");
        body.Add(new StringContent(mode), "mode");
        if (mode != "raw" && context.Length > 0)
            body.Add(new StringContent(context), "context");
        using var response = await http.PostAsync("v1/audio/transcriptions", body, token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Transcript>(token)
            ?? throw new InvalidDataException("Missing transcript.");
    }

    public async Task<Activity?> GetActivity(CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(1500);
        try { return await http.GetFromJsonAsync<Activity>("activity", timeout.Token); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    public void Dispose() => http.Dispose();
}
