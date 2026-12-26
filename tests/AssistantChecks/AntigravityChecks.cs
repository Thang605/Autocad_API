using System.Diagnostics;
using System.Text.Json.Nodes;
using Civil3D.Assistant.Host;
using Civil3D.Assistant;

internal static class AntigravityChecks
{
    public static async Task Run(string root)
    {
        var settings = new AssistantSettings { Provider = "antigravity", ApiKeyEnvironmentVariable = "" };
        string path = Path.Combine(root, "cấu hình ACP.json");
        settings.Validate();
        settings.Save(path);
        Checks.That(AssistantSettings.Load(path).Provider == "antigravity", "Lưu và đọc Antigravity không cần API key, endpoint hoặc model");
        settings.Provider = "";
        await Checks.Throws(() => Task.Run(() => settings.Validate()), "HTTP vẫn cần cấu hình, không ngầm dùng Antigravity");
        settings.Provider = "anthropic";
        await Checks.Throws(() => Task.Run(() => settings.Validate()), "Anthropic vẫn cần cấu hình khi chuyển từ ACP");
        settings.Provider = "antigravity";
        settings.Endpoint = "https://example.org/v1/chat/completions";
        settings.Model = "dự phòng";
        settings.Save(path);
        Checks.That(AssistantSettings.Load(path).Model == "dự phòng", "Chuyển qua ACP không làm mất model HTTP");
        await JournalPrivacy(root);
        await RunAcp(path, root, settings);
    }

    private static async Task JournalPrivacy(string root)
    {
        var bridge = new FakeBridge();
        string folder = Directory.CreateDirectory(Path.Combine(root, "journal-privacy")).FullName;
        var plans = new ProfilePlans(bridge, folder);
        string other = Guid.NewGuid().ToString("N");
        var record = new JsonObject { ["session"] = bridge.Session!.PublicInfo(), ["document_id"] = "doc-B",
            ["operation_id"] = other, ["status"] = "verified", ["name"] = "ngoài phạm vi" };
        File.WriteAllText(Path.Combine(folder, other + ".json"), record.ToJsonString());
        record["document_id"] = "doc-A"; record["session"] = new JsonObject();
        File.WriteAllText(Path.Combine(folder, "other-session.json"), record.ToJsonString());
        Checks.That(plans.Recent("doc-A").Count == 0, "Không gửi nhật ký khác phiên hoặc bản vẽ");
        await Checks.Throws(() => plans.ReconcileAsync(other, default, "doc-A"), "Không đối soát nhầm bản vẽ");
    }

    private static async Task RunAcp(string path, string root, AssistantSettings settings)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(65));
        var ct = timeout.Token;
        await using var bridge = new MockBridgeServer(Path.Combine(root, "acp-sessions"));
        string dotnet = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
        string hostDll = typeof(McpTools).Assembly.Location;
        var transport = new ModelContextProtocol.Client.StdioClientTransport(new()
        {
            Command = dotnet, Name = "Phiên thử ACP",
            Arguments = [hostDll, "--mcp", "--settings", path, "--session-directory", Path.Combine(root, "acp-sessions"),
                "--journal-directory", Path.Combine(root, "acp-journal")]
        });
        await using var tools = new McpConnection(await ModelContextProtocol.Client.McpClient.CreateAsync(transport, cancellationToken: ct));
        (await tools.CallAsync("civil_connect", new() { ["pid"] = Environment.ProcessId }, ct)).RequireSuccess();
        var events = new List<JsonObject>();
        ProcessStartInfo Start(string cwd) => new(dotnet)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = cwd,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { typeof(FixtureAcp).Assembly.Location, "--fixture-acp" }
        };
        await AssistantTimeoutChecks.Run(tools, Start, ct);
        AntigravityConversation? active = null;
        int asked = 0;
        void Receive(JsonObject e)
        {
            events.Add(e);
            if (e.Text("type") != "acp_permission") return;
            asked++;
            active!.ResolvePermission("stale", false);
            active.ResolvePermission(e.Text("id"), asked == 1);
        }
        await using var session = active = new AntigravityConversation(settings, tools, Receive, Start);
        await session.AskAsync("Nâng trắc dọc", ct);
        Checks.That(events.Any(e => e.Text("type") == "approval") && bridge.State.Writes == 0,
            "ACP qua tiến trình MCP riêng: không cho ghi hoặc đổi phiên; đề xuất chờ duyệt");
        Checks.That(events.Any(e => e.Text("text") == "Đã xem trước") && !events.Any(e => e.Text("text").Contains("nội bộ")),
            "Chỉ ghép tin nhắn của phiên, bỏ suy luận và thông báo phiên khác");
        Checks.That(events.Any(e => e.Text("type") == "progress" && e.Text("tool") == "civil_plan_profile_shift" && e.Number("step") == 1) &&
            events.Any(e => e.Text("type") == "tool_result" && e.Number("elapsed_ms") >= 0), "Báo đúng bước và thời gian chạy của công cụ");
        await Checks.Throws(() => session.AskAsync("xen ngang", ct), "Không cho gửi tiếp khi đang chờ duyệt");
        await session.DecideAsync(false, ct);
        Checks.That(bridge.State.Writes == 0 && events.Last()["result"]!.AsObject().Text("status") == "cancelled", "Từ chối không ghi");
        await session.AskAsync("Thử lại", ct);
        Checks.That(asked == 2, "Chỉ hỏi quyền một lần mỗi lượt đối với đúng máy chủ và công cụ được phép.");
        await session.DecideAsync(true, ct);
        Checks.That(bridge.State.Writes == 1 && events.Last()["result"]!.AsObject().Text("status") == "verified", "Duyệt đúng kế hoạch rồi kiểm chứng qua MCP");
        await Checks.Throws(() => session.DecideAsync(true, ct), "Không ghi lặp khi duyệt lại");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cancel.CancelAfter(700);
        try { await session.AskAsync("Chờ hủy", cancel.Token); throw new Exception("Chưa hủy"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        await session.AskAsync("Phiên mới", ct);
        Checks.That(events.Last().Text("text") == "Đã xem trước" && bridge.State.Writes == 1,
            "Hủy phiên đang chạy, kết nối lại sạch, không áp dụng kế hoạch cũ");
        try { await session.AskAsync("Cần đăng nhập", ct); throw new Exception("Thiếu lỗi đăng nhập"); }
        catch (InvalidOperationException ex)
        { Checks.That(ex.Message.Contains("đăng nhập", StringComparison.OrdinalIgnoreCase) && !ex.Message.Contains("sensitive"), "Lỗi ACP yêu cầu đăng nhập không lộ dữ liệu chẩn đoán"); }

        int sessionPrompts = 0;
        await using var remembered = new AntigravityConversation(settings, tools, e =>
        {
            if (e.Text("type") == "acp_permission")
            {
                sessionPrompts++;
                active!.ResolvePermission(e.Text("id"), allow: true, allowSession: true);
            }
        }, Start);
        active = remembered;
        await remembered.AskAsync("Nâng trắc dọc", ct);
        await remembered.DecideAsync(false, ct);
        await remembered.AskAsync("Ghi nhớ phiên", ct);
        await remembered.DecideAsync(false, ct);
        Checks.That(sessionPrompts == 1, "Cho phép cả phiên ghi nhớ quyền đọc/xem trước trong phiên mà không hỏi lặp lại");
    }
}
