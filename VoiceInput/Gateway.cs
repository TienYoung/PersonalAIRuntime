using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VoiceInput;

internal sealed class Gateway
{
    private readonly HttpClient http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("http://127.0.0.1:8765/"),
        Timeout = TimeSpan.FromSeconds(90)
    };
    private record Health(bool Ready, string Model, bool Editor);
    internal bool EditorReady { get; private set; }
    internal record Transcript(string Text, string? Mode,
        [property: System.Text.Json.Serialization.JsonPropertyName("raw_text")] string? RawText);
    internal record Activity(bool Active, bool RemoteActive, bool RemoteRecent);

    public async Task<bool> Ready()
    {
        using var timeout = new CancellationTokenSource(1500);
        try
        {
            var health = await http.GetFromJsonAsync<Health>("health", timeout.Token);
            EditorReady = health?.Editor == true;
            return health is { Ready: true, Model: "Qwen/Qwen3-ASR-1.7B" };
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    public async Task<Transcript> Recognize(byte[] wav, string mode, string context)
    {
        using var body = new MultipartFormDataContent();
        body.Add(new ByteArrayContent(wav), "file", "speech.wav");
        body.Add(new StringContent("zh"), "language");
        body.Add(new StringContent(mode), "mode");
        if (mode != "raw" && context.Length > 0)
            body.Add(new StringContent(context), "context");
        using var response = await http.PostAsync("v1/audio/transcriptions", body);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Transcript>()
            ?? throw new InvalidDataException("Missing transcript.");
    }

    public async Task<Activity?> GetActivity()
    {
        using var timeout = new CancellationTokenSource(1500);
        try { return await http.GetFromJsonAsync<Activity>("activity", timeout.Token); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public Task Close()
    {
        http.Dispose();
        return Task.CompletedTask;
    }
}
