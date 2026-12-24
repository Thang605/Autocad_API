using System.Text.Json.Nodes;
using Civil3D.Assistant.Host.Voice;

namespace Civil3D.Assistant.Host;

public sealed partial class AssistantRuntime
{
    private readonly IVoiceSession _voice = voice ?? new VoiceSession(settings.Voice);
    private string _spokenReply = "";

    private void VoiceState(string state) => Emit(new() { ["type"] = "voice", ["state"] = state });

    private void ReceiveConversation(JsonObject item)
    {
        // Never speak tool payloads, reasoning, identifiers or raw diagnostic output.
        if (item.Text("type") == "message") _spokenReply = item.Text("text");
        if (item.Text("type") == "approval")
            _spokenReply = "Kế hoạch đã sẵn sàng, chưa thay đổi bản vẽ. Hãy kiểm tra bảng trước và sau, rồi bấm Duyệt thay đổi hoặc Bỏ kế hoạch.";
        if (item.Text("type") == "result" && item["result"] is JsonObject result)
            _spokenReply = result.Text("status") switch
            {
                "verified" when result.Text("kind") == "alignment" => "Đã tạo và kiểm tra hình học tim tuyến.",
                "verified" when result.Text("kind") == "intersection" => "Đã tìm thấy nút giao của hai tuyến tại vị trí đã duyệt.",
                "verified" when result.Text("kind") == "profile_redraw" => "Đã vẽ lại và hậu kiểm khung trắc dọc, bộ bảng cùng các đường trắc dọc.",
                "wizard_pending" => "Hãy hoàn tất trình tạo nút giao trong Civil rồi bấm Đối soát.",
                "verified" => "Đã thực hiện và đọc lại trắc dọc để kiểm chứng kết quả. Xem chi tiết trong hội thoại.",
                "cancelled" => "Đã bỏ kế hoạch, chưa gửi thao tác ghi.",
                "unknown_commit" => "Chưa xác định thao tác đã ghi hay chưa. Hãy đối soát, không gửi lại thao tác ghi.",
                _ => "Thao tác cần kiểm tra thêm. Xem kết quả trong hội thoại."
            };
        Emit(item);
    }

    private async Task SpeakReplyAsync(CancellationToken ct)
    {
        if (!settings.Voice.Enabled || !settings.Voice.SpeakReplies || _spokenReply.Length == 0) return;
        try
        {
            VoiceState("speaking");
            await _voice.SpeakAsync(_spokenReply, ct);
        }
        // Interrupting playback must not discard a preview awaiting manual approval.
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { EmitError("Không phát được giọng đọc; nội dung và kế hoạch vẫn có trong hội thoại."); }
    }
}
