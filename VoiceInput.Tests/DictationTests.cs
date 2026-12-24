using System.Net;
using System.Net.Http.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace VoiceInput.Tests;

[TestClass]
public sealed class DictationTests
{
    private sealed class Microphone : IRecorder
    {
        private readonly TaskCompletionSource<byte[]> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<byte[]> Completion => completion.Task;
        public bool Disposed { get; private set; }
        public void Start() { }
        public void Stop() => completion.TrySetResult([1, 2]);
        public void Dispose() => Disposed = true;
    }

    private sealed class Handler : HttpMessageHandler
    {
        public List<Dictionary<string, string>> Requests { get; } = [];
        public Func<CancellationToken, Task<HttpResponseMessage>> Reply { get; set; } =
            _ => Task.FromResult(Ok(new { text = "edited", mode = "clean", raw_text = "original" }));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Content is MultipartFormDataContent form)
            {
                var fields = new Dictionary<string, string>();
                foreach (var part in form)
                {
                    var key = part.Headers.ContentDisposition!.Name!.Trim('"');
                    if (key != "file") fields[key] = await part.ReadAsStringAsync(token);
                }
                Requests.Add(fields);
            }
            return await Reply(token);
        }
    }

    private static HttpResponseMessage Ok(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [TestMethod]
    public async Task StopSubmitsOnceAndKeepsOriginal()
    {
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        var mic = new Microphone();
        var session = new DictationSession(gateway, () => mic, () => 0);
        var states = new List<DictationState>();
        session.StateChanged += () => states.Add(session.State);
        var operation = session.RecordAsync(DictationMode.Clean, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(DictationMode.Raw, default));
        session.StopRecording();
        var result = await operation;
        CollectionAssert.AreEqual(new[] { DictationState.Recording, DictationState.Transcribing, DictationState.Idle }, states);
        Assert.IsTrue(mic.Disposed);
        Assert.AreEqual("original", result?.RawText);
        Assert.AreEqual("edited", session.Last?.Text);
        Assert.AreEqual("clean", handler.Requests.Single()["mode"]);
        Assert.AreEqual("zh", handler.Requests.Single()["language"]);
    }

    [TestMethod]
    public async Task CancelRecordingReleasesDeviceWithoutUploading()
    {
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        var mic = new Microphone();
        var session = new DictationSession(gateway, () => mic, () => 0);
        using var source = new CancellationTokenSource();
        var operation = session.RecordAsync(DictationMode.Clean, source.Token);
        source.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => operation);
        Assert.IsTrue(mic.Disposed);
        Assert.AreEqual(0, handler.Requests.Count);
        Assert.AreEqual(DictationState.Idle, session.State);
    }

    [TestMethod]
    public async Task CanceledRequestAndHttpFailureAllowRetry()
    {
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        var session = new DictationSession(gateway);
        using var source = new CancellationTokenSource();
        handler.Reply = async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Ok(new { text = "unexpected" });
        };
        var pending = session.TranscribeAsync([1], DictationMode.Polish, source.Token);
        Assert.AreEqual(DictationState.Transcribing, session.State);
        source.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        handler.Reply = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        await Assert.ThrowsAsync<HttpRequestException>(() => session.TranscribeAsync([1], DictationMode.Raw, default));
        Assert.AreEqual(DictationState.Idle, session.State);
        Assert.IsFalse(session.HasContext);
        handler.Reply = _ => Task.FromResult(Ok(new { text = "retry" }));
        Assert.AreEqual("retry", (await session.TranscribeAsync([1], DictationMode.Raw, default)).Text);
    }

    [TestMethod]
    public async Task ContextExpiresPerEntryAndRawBypassesIt()
    {
        long time = 0;
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        var session = new DictationSession(gateway, () => throw new InvalidOperationException(), () => time);
        async Task Send(string text, DictationMode mode = DictationMode.Clean)
        {
            handler.Reply = _ => Task.FromResult(Ok(new { text, mode = "raw" }));
            await session.TranscribeAsync([1], mode, default);
        }
        await Send("first");
        await Send("second");
        time = 1;
        await Send("\U0001F600" + new string('a', 199));
        await Send("fourth");
        await Send("raw", DictationMode.Raw);
        Assert.IsFalse(handler.Requests.Last().ContainsKey("context"));
        await Send("fifth", DictationMode.Polish);
        Assert.AreEqual($"second\n{new string('a', 199)}\nfourth", handler.Requests.Last()["context"]);
        time = 300_000;
        Assert.IsTrue(session.HasContext);
        time++;
        Assert.IsFalse(session.HasContext);
        await Send("sixth");
        Assert.IsFalse(handler.Requests.Last().ContainsKey("context"));
        session.ClearContext();
        Assert.IsFalse(session.HasContext);
        Assert.AreEqual("sixth", session.Last?.Text);
    }

    [TestMethod]
    public async Task DeviceFailureAllowsRetryAndShortRecordingSkipsUpload()
    {
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        int attempts = 0;
        var session = new DictationSession(gateway,
            () => ++attempts == 1 ? throw new IOException("Device unavailable") : new ShortRecording(), () => 0);
        await Assert.ThrowsAsync<IOException>(() => session.RecordAsync(DictationMode.Raw, default));
        Assert.AreEqual(DictationState.Idle, session.State);
        Assert.IsNull(await session.RecordAsync(DictationMode.Clean, default));
        Assert.AreEqual(DictationState.Idle, session.State);
        Assert.AreEqual(0, handler.Requests.Count);
    }

    private sealed class ShortRecording : IRecorder
    {
        public Task<byte[]> Completion => Task.FromResult(Array.Empty<byte>());
        public void Start() { }
        public void Stop() { }
        public void Dispose() { }
    }

    [TestMethod]
    public async Task EmptySpeechPreservesPreviousResult()
    {
        var handler = new Handler();
        using var gateway = new Gateway(handler);
        var session = new DictationSession(gateway);
        var previous = await session.TranscribeAsync([1], DictationMode.Clean, default);
        handler.Reply = _ => Task.FromResult(Ok(new { text = "" }));
        await session.TranscribeAsync([1], DictationMode.Raw, default);
        Assert.AreSame(previous, session.Last);
        Assert.IsTrue(session.HasContext);
    }

    [TestMethod]
    public async Task RemoteActivityUsesWireNamesAndBlocksStopWhileBusy()
    {
        using var gateway = new Gateway(new Handler
        {
            Reply = _ => Task.FromResult(Ok(new { active = true, remote_active = true, remote_recent = true }))
        });
        Assert.AreEqual(new Gateway.Activity(true, true, true), await gateway.GetActivity());
        await Assert.ThrowsAsync<InvalidOperationException>(() => BackendControl.StopAsync(gateway, default));
    }
}
