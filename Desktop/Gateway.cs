using System;
using System.Diagnostics;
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
    private Process? child;
    public string? Error { get; private set; }
    public bool Running => child is { HasExited: false };

    private record Health(bool Ready, string Model);
    private record Transcript(string Text);

    public async Task<bool> Ready()
    {
        using var timeout = new CancellationTokenSource(1500);
        try
        {
            return await http.GetFromJsonAsync<Health>("health", timeout.Token)
                is { Ready: true, Model: "Qwen/Qwen3-ASR-1.7B" };
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    public void Start()
    {
        if (Running) return;
        child?.Dispose();
        Error = null;
        var info = new ProcessStartInfo("wsl.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true,
            ArgumentList = { "--cd", AppContext.BaseDirectory.TrimEnd('\\'),
                "--exec", "/usr/bin/python3", "./gateway.py", "desktop" }
        };
        child = Process.Start(info) ?? throw new InvalidOperationException("Could not start WSL");
        child.ErrorDataReceived += (sender, e) =>
        {
            if (sender == child && !string.IsNullOrWhiteSpace(e.Data)) Error = e.Data;
        };
        child.BeginErrorReadLine();
        child.BeginOutputReadLine();
    }

    public async Task<string> Recognize(byte[] wav)
    {
        using var body = new MultipartFormDataContent();
        body.Add(new ByteArrayContent(wav), "file", "speech.wav");
        body.Add(new StringContent("zh"), "language");
        using var response = await http.PostAsync("v1/audio/transcriptions", body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Transcript>())?.Text?.Trim() ?? "";
    }

    public async Task Close()
    {
        http.Dispose();
        if (Running)
        {
            child!.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        child?.Dispose();
    }
}
