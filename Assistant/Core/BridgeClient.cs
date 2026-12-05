using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public interface IBridgeClient
{
    BridgeSession? Session { get; }
    Task<JsonObject> ConnectAsync(int? pid, CancellationToken ct);
    Task<JsonObject> RequestAsync(string route, JsonObject payload, CancellationToken ct);
    Task<JsonObject> OperationAsync(string id, CancellationToken ct);
}

public sealed class BridgeClient(HttpClient http, BridgeDiscovery discovery) : IBridgeClient
{
    public BridgeSession? Session { get; private set; }

    public async Task<JsonObject> ConnectAsync(int? pid, CancellationToken ct)
    {
        var candidates = await discovery.FindAsync(pid, ct);
        Session = null;
        if (candidates.Count != 1)
            return new JsonObject
            {
                ["status"] = "error",
                ["error_code"] = candidates.Count == 0 ? "bridge_not_connected" : "ambiguous_session",
                ["message"] = candidates.Count == 0
                    ? "Chưa có plugin/bridge phù hợp. Mở Civil 3D và bật AT_Khoi_Dong_Mcp_Bridge; bản plugin phải hỗ trợ trợ lý AI."
                    : "Có nhiều phiên Civil 3D. Chọn PID cụ thể.",
                ["sessions"] = new JsonArray(candidates.Select(s => (JsonNode)s.PublicInfo()).ToArray())
            };
        Session = candidates[0];
        return new JsonObject { ["status"] = "ok", ["session"] = Session.PublicInfo() };
    }

    public async Task<JsonObject> RequestAsync(string route, JsonObject payload, CancellationToken ct)
    {
        var session = Session ?? throw new InvalidOperationException("Chưa kết nối Civil 3D.");
        if (!await discovery.CheckAsync(session, ct))
            throw new InvalidOperationException("Phiên Civil 3D đã dừng hoặc thay đổi. Kết nối lại trước khi thao tác.");
        return await SendAsync(session, HttpMethod.Post, route, payload, ct);
    }

    public async Task<JsonObject> OperationAsync(string id, CancellationToken ct)
    {
        var session = Session ?? throw new InvalidOperationException("Chưa kết nối.");
        if (!await discovery.CheckAsync(session, ct))
            return JsonData.Error("session_changed", "Phiên đã thay đổi; journal cũ không còn đáng tin.");
        return await SendAsync(session, HttpMethod.Get, "/operation?id=" + Uri.EscapeDataString(id), null, ct);
    }

    private async Task<JsonObject> SendAsync(BridgeSession session, HttpMethod method,
        string route, JsonObject? payload, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"http://127.0.0.1:{session.Port}{route}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        if (payload != null) request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(55));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(bytes, timeout.Token)) > 0)
        {
            if (buffer.Length + read > 4 * 1024 * 1024)
                throw new InvalidOperationException("Phản hồi vượt 4 MiB; dùng bộ lọc/phân trang.");
            buffer.Write(bytes, 0, read);
        }
        var result = JsonData.Object(Encoding.UTF8.GetString(buffer.ToArray()));
        if (!response.IsSuccessStatusCode && result.Text("status") != "unknown_commit") result["status"] = "error";
        return result;
    }
}
