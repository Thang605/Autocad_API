using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant.Host;

/// <summary>Một client ACP, không phải bộ chuyển đổi Chat Completions. Mỗi lượt chỉ gửi một prompt cho agy.</summary>
internal sealed class AcpClient(Process process, Func<JsonObject, CancellationToken, Task<bool>> askPermission) : IAsyncDisposable
{
    private string _session = "";
    private int _nextId;
    private readonly Task _drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
    private const string LoginMessage = "Cần đăng nhập Antigravity. Mở Cấu hình Trợ lý AI → Đăng nhập Google rồi thử lại.";

    internal async Task OpenAsync(JsonObject server, CancellationToken ct)
    {
        var init = await RequestAsync("initialize", new()
        {
            ["protocolVersion"] = 1, ["clientCapabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "civil3d-assistant", ["version"] = "1.0.0" }
        }, null, ct);
        if (init.Number("protocolVersion") != 1) throw new InvalidOperationException("Phiên bản ACP không tương thích.");
        var session = await RequestAsync("session/new", new()
        {
            ["cwd"] = process.StartInfo.WorkingDirectory, ["mcpServers"] = new JsonArray(server),
            ["_meta"] = new JsonObject { ["antigravity"] = new JsonObject
                { ["eagerMcpServers"] = new JsonArray(AcpToolPipe.ServerName) } }
        }, null, ct);
        _session = session.Text("sessionId");
        if (string.IsNullOrWhiteSpace(_session)) throw new InvalidOperationException("Antigravity chưa cấp mã phiên.");
        if (session["modes"] is JsonObject modes && modes.Text("currentModeId") is not ("" or "default"))
        {
            if (modes["availableModes"] is not JsonArray options || !options.OfType<JsonObject>().Any(m => m.Text("id") == "default"))
                throw new InvalidOperationException("Phiên Antigravity không hỗ trợ chế độ cần xác nhận. Kiểm tra CLI.");
            await RequestAsync("session/set_mode", new() { ["sessionId"] = _session, ["modeId"] = "default" }, null, ct);
        }
    }

    internal async Task<string> PromptAsync(string text, CancellationToken ct)
    {
        var reply = new StringBuilder();
        var result = await RequestAsync("session/prompt", new()
        {
            ["sessionId"] = _session,
            ["prompt"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text })
        }, reply, ct);
        if (result.Text("stopReason") != "end_turn")
            throw new InvalidOperationException("Antigravity đã dừng trước khi hoàn tất. Hãy kiểm tra hạn mức hoặc rút gọn câu hỏi.");
        return reply.ToString().Trim();
    }

    private async Task<JsonObject> RequestAsync(string method, JsonObject args, StringBuilder? reply, CancellationToken ct)
    {
        int id = ++_nextId;
        await SendAsync(new() { ["method"] = method, ["params"] = args, ["id"] = id }, ct);
        while (true)
        {
            // Trên Windows việc đọc pipe có thể bỏ qua token. Lượt bị hủy sẽ bỏ hẳn client, không đọc chồng.
            string? line = await process.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(ct);
            if (line == null) throw new InvalidOperationException("Antigravity CLI đã dừng. Kiểm tra đăng nhập và kết nối lại.");
            if (line.Length > 4000000) throw new InvalidOperationException("Gói dữ liệu ACP quá lớn.");
            if (string.IsNullOrWhiteSpace(line)) continue;
            var msg = JsonData.Object(line);
            if (msg["method"] != null)
            {
                if (msg["id"] != null) await HandleRequestAsync(msg, ct);
                else if (reply != null && msg.Text("method") == "session/update" && msg["params"] is JsonObject p &&
                    p.Text("sessionId") == _session && p["update"] is JsonObject update &&
                    update.Text("sessionUpdate") == "agent_message_chunk" && update["content"] is JsonObject content && content.Text("type") == "text")
                {
                    reply.Append(content.Text("text"));
                    if (reply.Length > 120000) throw new InvalidOperationException("Phản hồi quá dài, hãy thu hẹp yêu cầu.");
                }
                continue;
            }
            if (msg["id"] is not JsonValue value || !value.TryGetValue<int>(out int responseId) || responseId != id) continue;
            if (msg["error"] is JsonObject error)
            {
                long code = error.Number("code");
                throw new InvalidOperationException(code == -32000 ? LoginMessage :
                    $"Lỗi Antigravity ACP ({method}, mã {code}). Kiểm tra kết nối, hạn mức và phiên bản CLI.");
            }
            return msg["result"] as JsonObject ?? throw new InvalidOperationException("Phản hồi ACP không hợp lệ.");
        }
    }

    private async Task HandleRequestAsync(JsonObject msg, CancellationToken ct)
    {
        var response = new JsonObject { ["id"] = msg["id"]!.DeepClone() };
        if (msg.Text("method") == "session/request_permission")
        {
            var outcome = new JsonObject { ["outcome"] = "cancelled" };
            if (_session.Length > 0 && msg["params"] is JsonObject p && p.Text("sessionId") == _session &&
                p["toolCall"] is JsonObject tool && p["options"] is JsonArray options &&
                options.OfType<JsonObject>().FirstOrDefault(o => o.Text("kind") == "allow_once") is JsonObject once &&
                once.Text("optionId").Length > 0 && await askPermission(tool, ct))
            {
                outcome = new() { ["outcome"] = "selected", ["optionId"] = once.Text("optionId") };
            }
            response["result"] = new JsonObject { ["outcome"] = outcome };
        }
        else response["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" };
        await SendAsync(response, ct);
    }

    private async Task SendAsync(JsonObject msg, CancellationToken ct)
    {
        msg["jsonrpc"] = "2.0";
        await process.StandardInput.WriteLineAsync(msg.ToJsonString().AsMemory(), ct).WaitAsync(ct);
        await process.StandardInput.FlushAsync(ct).WaitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(600));
        try
        {
            if (!process.HasExited && _session.Length > 0)
                await SendAsync(new() { ["method"] = "session/cancel", ["params"] = new JsonObject { ["sessionId"] = _session } }, stop.Token);
            await process.StandardInput.DisposeAsync().AsTask().WaitAsync(stop.Token);
            await process.WaitForExitAsync(stop.Token);
            await _drain.WaitAsync(stop.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or InvalidOperationException) { }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }
    }
}
