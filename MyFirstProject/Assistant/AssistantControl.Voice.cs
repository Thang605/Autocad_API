using System.Windows.Forms;
using System.Text.Json.Nodes;
using Civil3D.Assistant;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl
{
    private Button _microphone = null!;
    private bool _voiceEnabled, _recording;

    private Button BuildMicrophoneButton()
    {
        _microphone = FormBuilder.ActionButton("Nói", minWidth: 100);
        _microphone.AccessibleName = "Nói tiếng Việt hoặc kết thúc thu âm";
        _microphone.Click += async (_, _) => await SendAsync(_recording ? "voice_stop" : "voice_start");
        _tips.SetToolTip(_microphone, "Bấm để bắt đầu thu micro; bấm Nói xong để gửi. Dừng hủy thu âm hoặc dừng đọc. Không duyệt thay đổi bằng lời nói.");
        return _microphone;
    }

    private void SetVoiceState(string state)
    {
        if (state is "recording" or "transcribing" or "speaking")
        {
            _phase = "";
            _deadline = null; // Bắt đầu lại hạn AI khi nhận acp_start, không tính thời gian thu và phát.
        }
        _recording = state == "recording";
        _microphone.Text = _recording ? "Nói xong" : "Nói";
        UpdateVoiceButton();
        _status.Text = state switch
        {
            "recording" => "Đang thu micro tiếng Việt — bấm Nói xong để gửi hoặc Dừng để hủy.",
            "transcribing" => "Đang chuyển giọng nói tiếng Việt thành chữ trên máy...",
            "thinking" => "Đã nhận lời nói. Đang xử lý yêu cầu...",
            "speaking" => "Trợ lý đang đọc trả lời — bấm Dừng để ngắt.",
            _ => _status.Text
        };
    }

    private void UpdateVoiceButton() => _microphone.Enabled = _recording || (_voiceEnabled && !_busy && !_hasPlan);
}
