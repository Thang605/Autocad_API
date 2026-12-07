using System.Text.Json.Serialization;

namespace Civil3D.Assistant;

public sealed class VoiceSettings
{
    public bool Enabled { get; set; }
    public bool SpeakReplies { get; set; } = true;
    public string InstallRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Civil3D_Tools_AI", "voice");
    public int MaxRecordingSeconds { get; set; } = 30;
    [JsonIgnore] public string WhisperExecutable => Path.Combine(InstallRoot, "whisper", "Release", "whisper-cli.exe");
    [JsonIgnore] public string WhisperModel => Path.Combine(InstallRoot, "models", "ggml-large-v3-turbo-q5_0.bin");
    [JsonIgnore] public string PiperExecutable => Path.Combine(InstallRoot, "piper", "piper.exe");
    [JsonIgnore] public string PiperModel => Path.Combine(InstallRoot, "models", "vi_VN-vais1000-medium.onnx");

    public void Validate()
    {
        if (!Path.IsPathFullyQualified(InstallRoot) || MaxRecordingSeconds is < 3 or > 60)
            throw new InvalidOperationException("Thư mục voice phải là đường dẫn tuyệt đối; giới hạn thu âm từ 3 đến 60 giây.");
    }

    public void RequireInstalled()
    {
        Validate();
        if (!Enabled) throw new InvalidOperationException("Chưa bật giọng nói tiếng Việt trong Cấu hình.");
        foreach (string path in new[] { WhisperExecutable, WhisperModel, PiperExecutable, PiperModel, PiperModel + ".json" })
            if (!File.Exists(path)) throw new InvalidOperationException("Thiếu gói giọng nói tiếng Việt. Chạy trình cài voice và kiểm tra thư mục trong Cấu hình.");
    }
}
