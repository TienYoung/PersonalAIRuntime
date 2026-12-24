using System;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;

namespace VoiceInput;

internal interface IRecorder : IDisposable
{
    Task<byte[]> Completion { get; }
    void Start();
    void Stop();
}

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class Recorder : IRecorder
{
    private readonly WaveInEvent mic = new()
    {
        DeviceNumber = -1, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50
    };
    private readonly MemoryStream pcm = new();
    private readonly TaskCompletionSource<byte[]> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<byte[]> Completion => result.Task;

    public void Start()
    {
        mic.DataAvailable += (_, e) =>
        {
            pcm.Write(e.Buffer, 0, e.BytesRecorded);
            if (pcm.Length >= 119 * 32000) Stop();
        };
        mic.RecordingStopped += (_, e) =>
        {
            if (e.Exception != null) { result.TrySetException(e.Exception); return; }
            if (pcm.Length < 8000) { result.TrySetResult([]); return; }
            try { result.TrySetResult(ToWave(pcm)); }
            catch (Exception error) { result.TrySetException(error); }
        };
        mic.StartRecording();
    }

    private static byte[] ToWave(MemoryStream samples)
    {
        using var wav = new MemoryStream();
        using (var writer = new WaveFileWriter(wav, new WaveFormat(16000, 16, 1)))
            writer.Write(samples.GetBuffer(), 0, (int)samples.Length);
        return wav.ToArray();
    }

    public void Stop() => mic.StopRecording();
    public void Dispose()
    {
        mic.Dispose();
        pcm.Dispose();
    }
}
