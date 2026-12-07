using NAudio.Wave;

namespace Civil3D.Assistant.Host.Voice;

public interface IVoiceSession
{
    Task<string> ListenAsync(Action<string> state, CancellationToken ct);
    void StopRecording();
    Task SpeakAsync(string text, CancellationToken ct);
}

/// <summary>Audio hardware is owned solely by the external host, never by AutoCAD.</summary>
public sealed class VoiceSession(VoiceSettings settings) : IVoiceSession
{
    private readonly object _gate = new();
    private WaveInEvent? _input;
    private readonly LocalSpeechEngine _engine = new(settings);

    public async Task<string> ListenAsync(Action<string> state, CancellationToken ct)
    {
        settings.RequireInstalled();
        string root = NewTemporaryDirectory();
        try
        {
            string wave = Path.Combine(root, "microphone.wav");
            await RecordAsync(wave, state, ct);
            ct.ThrowIfCancellationRequested();
            state("transcribing");
            return await _engine.TranscribeAsync(wave, ct);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private async Task RecordAsync(string path, Action<string> state, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows() || WaveInEvent.DeviceCount == 0)
            throw new InvalidOperationException("Không tìm thấy micro Windows. Kiểm tra thiết bị và quyền Microphone cho ứng dụng desktop.");
        using var input = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 100 };
        using var writer = new WaveFileWriter(path, input.WaveFormat);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? failure = null;
        object writerGate = new();
        bool accepting = true;
        int totalBytes = 0, voicedSamples = 0;
        input.DataAvailable += (_, e) =>
        {
            lock (writerGate)
            {
                if (!accepting) return;
                try
                {
                    writer.Write(e.Buffer, 0, e.BytesRecorded); totalBytes += e.BytesRecorded;
                    for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
                        if (Math.Abs((int)BitConverter.ToInt16(e.Buffer, i)) > 400) voicedSamples++;
                }
                catch (Exception ex) { failure = ex; input.StopRecording(); }
            }
        };
        input.RecordingStopped += (_, e) => { failure ??= e.Exception; stopped.TrySetResult(); };
        lock (_gate) _input = input;
        try
        {
            input.StartRecording(); state("recording");
            using var stopAtLimit = new CancellationTokenSource(TimeSpan.FromSeconds(settings.MaxRecordingSeconds));
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, stopAtLimit.Token);
            using var registration = stop.Token.Register(StopRecording);
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(settings.MaxRecordingSeconds + 5));
            ct.ThrowIfCancellationRequested();
            if (failure != null) throw new InvalidOperationException("Không thu được micro. Kiểm tra thiết bị và thử lại.", failure);
            if (totalBytes < 6400 || voicedSamples < 800)
                throw new InvalidOperationException("Chưa nghe rõ lời nói; chưa gửi yêu cầu AI. Bấm Nói và thử lại gần micro hơn.");
        }
        finally
        {
            lock (_gate) { _input = null; input.StopRecording(); }
            // A delayed driver callback must not write to a disposed WAV writer after timeout.
            lock (writerGate) accepting = false;
        }
    }

    public void StopRecording()
    {
        lock (_gate) _input?.StopRecording();
    }

    public async Task SpeakAsync(string text, CancellationToken ct)
    {
        string root = NewTemporaryDirectory();
        try
        {
            string wave = Path.Combine(root, "reply.wav");
            await _engine.SynthesizeAsync(text, wave, ct);
            using var reader = new WaveFileReader(wave);
            using var output = new WaveOutEvent();
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            output.PlaybackStopped += (_, e) =>
            {
                if (e.Exception != null) stopped.TrySetException(e.Exception); else stopped.TrySetResult();
            };
            output.Init(reader); ct.ThrowIfCancellationRequested(); output.Play();
            using var registration = ct.Register(output.Stop);
            await stopped.Task.WaitAsync(TimeSpan.FromMinutes(3), ct);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string NewTemporaryDirectory()
    {
        string root = Path.Combine(Path.GetTempPath(), "Civil3D-Voice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
