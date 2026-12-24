using System.Diagnostics;
using System.Text.Json.Nodes;
using Civil3D.Assistant;
using Civil3D.Assistant.Host;

internal static class AssistantTimeoutChecks
{
    // Cố tình bỏ qua token để mô phỏng nguồn dữ liệu hoặc đường truyền không hủy được.
    private sealed class UnresponsiveTools(IAssistantTools tools) : IAssistantTools
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<JsonObject> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<JsonArray> SchemasAsync(CancellationToken ct) => tools.SchemasAsync(ct);
        public Task<JsonObject> CallAsync(string name, JsonObject args, CancellationToken ct)
        {
            if (name != "civil_surface_check") return tools.CallAsync(name, args, ct);
            Entered.TrySetResult();
            return Release.Task;
        }
    }

    public static async Task Run(IAssistantTools tools, Func<string, ProcessStartInfo> start, CancellationToken ct)
    {
        using var http = new HttpClient();
        using var input = new StringReader("{\"action\":\"cancel\"}\n");
        using var output = new StringWriter();
        await new AssistantRuntime(new(), "", 1, http, input: input, output: output).RunAsync().WaitAsync(ct);
        Checks.That(!output.ToString().Contains("\"busy\""), "Không phát thừa tín hiệu rảnh khi Dừng tới sau lúc đã xong");
        var slow = new UnresponsiveTools(tools);
        var events = new System.Collections.Concurrent.ConcurrentQueue<JsonObject>();
        var settings = new AssistantSettings { Provider = "antigravity", ProviderTimeoutSeconds = 10 };
        await using var session = new AntigravityConversation(settings, slow, events.Enqueue, start);
        await session.AskAsync("Phiên mới", ct);
        settings.ProviderTimeoutSeconds = 1; // Thu ngắn hạn chờ chỉ trong fixture, không lưu cấu hình này.
        var watch = Stopwatch.StartNew();
        var turn = session.AskAsync("Kiểm tra Surface chậm", ct);
        try
        {
            await slow.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3), ct);
            try { await turn.WaitAsync(TimeSpan.FromSeconds(4), ct); throw new Exception("Thiếu báo hết hạn"); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            Console.WriteLine($"Hạn 1 giây, trả điều khiển sau {watch.Elapsed.TotalSeconds:F2} giây");
            settings.ProviderTimeoutSeconds = 10;
            await session.AskAsync("Phiên mới", ct).WaitAsync(TimeSpan.FromSeconds(6), ct);
            Checks.That(events.Last().Text("text") == "Đã xem trước", "Tự mở phiên mới dù công cụ cũ chưa trả lời");
        }
        finally
        {
            slow.Release.TrySetResult(new JsonObject { ["status"] = "awaiting_approval", ["plan_id"] = "stale" });
            try { await turn.WaitAsync(TimeSpan.FromSeconds(3)); } catch (OperationCanceledException) { }
        }
        Checks.That(!events.Any(e => e.Text("type") == "approval" || e.Text("tool") == "civil_surface_check" && e.Text("type") == "tool_result"),
            "Không nhận kết quả hay kế hoạch tới muộn sau hết hạn");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var stuck = session.AskAsync("CLI không phản hồi", stop.Token);
        stop.CancelAfter(300);
        watch.Restart();
        try { await stuck.WaitAsync(TimeSpan.FromSeconds(3), ct); throw new Exception("Thiếu báo dừng"); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested) { }
        Console.WriteLine($"Hủy khi CLI không đọc đầu vào: {watch.Elapsed.TotalSeconds:F2} giây (gồm 300 ms trước hủy)");
        await session.AskAsync("Phiên mới", ct);
        Checks.That(events.Last().Text("text") == "Đã xem trước", "Gửi lại được sau khi dừng CLI không hợp tác");
    }
}
