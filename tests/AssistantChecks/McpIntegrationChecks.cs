using Civil3D.Assistant;
using Civil3D.Assistant.Host;
using ModelContextProtocol.Client;
using System.Reflection;
using System.Text.Json.Nodes;

internal static class McpIntegrationChecks
{
    public static async Task Run(string root)
    {
        string sessions = Path.Combine(root, "sessions");
        string journal = Path.Combine(root, "journal");
        string config = Path.Combine(root, "settings.json");
        new AssistantSettings().Save(config);
        await using var server = new MockBridgeServer(sessions);
        string hostDll = typeof(McpTools).Assembly.Location;
        // Launch the real packaged protocol server, with fixture-only session/journal roots.
        var transport = new StdioClientTransport(new()
        {
            Command = "dotnet", Arguments = [hostDll, "--mcp", "--settings", config,
                "--session-directory", sessions, "--journal-directory", journal], Name = "Civil3D integration fixture"
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
        await using var tools = new McpConnection(client);
        var schemas = await tools.SchemasAsync(timeout.Token);
        Checks.That(schemas.Count == 15, "real MCP initialize/tools/list exposes 15 tools with schemas");
        var names = schemas.Select(s => s!["function"]!["name"]!.GetValue<string>()).ToArray();
        Checks.That(names.Contains("civil_apply_plan") && names.Contains("library_search") &&
            names.Contains("civil_profile_catalog") && names.Contains("civil_plan_profile_redraw"),
            "MCP read/write/library/profile-redraw tools registered");
        var connected = await tools.CallAsync("civil_connect", new() { ["pid"] = Environment.ProcessId }, timeout.Token);
        Checks.That(connected.Text("status") == "ok" && connected["context"]!["document_id"]!.GetValue<string>() == "doc-A",
            "MCP tools/call discovers authenticated fixture session and pins document");
        Checks.That(!connected.ToJsonString().Contains(server.Token), "session response never exposes pairing token");

        using var handler = new MockProviderHandler();
        handler.Answers.Enqueue(MockProviderHandler.Tool("civil_profile", new() { ["handle"] = "AB" }, "read-1"));
        handler.Answers.Enqueue(MockProviderHandler.Tool("civil_plan_profile_shift", new()
            { ["handle"] = "AB", ["delta"] = 0.25, ["start"] = null, ["end"] = null }, "plan-1"));
        using var http = new HttpClient(handler);
        var settings = new AssistantSettings { Endpoint = "http://127.0.0.1/v1/chat/completions", Model = "fixture" };
        var events = new List<JsonObject>();
        var conversation = new Conversation(new ChatProvider(http, settings, _ => null), tools, 5, events.Add);
        await conversation.AskAsync("Nâng Profile đang chọn 0,25 đơn vị, cho tôi xem trước.", timeout.Token);
        Checks.That(events.Any(e => e.Text("type") == "approval") && server.State.Writes == 0,
            "end-to-end context -> model tool calls -> MCP -> profile preview does not write");
        Checks.That(!handler.LastRequest!["tools"]!.AsArray().Any(t => t!["function"]!["name"]!.GetValue<string>() == "civil_apply_plan"),
            "model cannot see apply tool in its schema");
        await conversation.DecideAsync(true, timeout.Token);
        Checks.That(events.Last()["result"]!["status"]!.GetValue<string>() == "verified" && server.State.Writes == 1,
            "UI approval -> real MCP -> HTTP write -> independent PVI readback verified");
        Checks.That(server.State.Profile["pvis"]![1]!["elevation"]!.GetValue<double>() == 20.25,
            "fixture geometry changed by exactly requested delta");

        handler.Answers.Enqueue(MockProviderHandler.Tool("civil_apply_plan", new() { ["approved"] = true, ["plan_id"] = "invented" }, "attack"));
        await conversation.AskAsync("Thử đường gọi không được cấp.", timeout.Token);
        Checks.That(server.State.Writes == 1 && events.Any(e => e["result"]?["error_code"]?.GetValue<string>() == "tool_forbidden"),
            "hallucinated direct write tool call is denied independently of model prompt");

        var roadArgs = JsonData.Object("""{"name":"Road B","points":[[1,2],[3,4]]}""");
        int initialWrites = server.State.Writes;
        handler.Answers.Enqueue(MockProviderHandler.Tool("civil_plan_alignment", roadArgs, "road-preview"));
        await conversation.AskAsync("Lập kế hoạch tuyến thử", timeout.Token);
        Checks.That(events.Last().Text("type") == "approval" && server.State.Writes == initialWrites, "road plan in conversation waits for approval");
        server.State.ThrowAfterCommit = true;
        await conversation.DecideAsync(true, timeout.Token);
        Checks.That(events.Last()["result"]?["status"]?.ToString() == "verified" && server.State.Writes == initialWrites + 1,
            "lost alignment response reconciles actual segments without re-dispatch");
        server.State.ThrowAfterCommit = false;
        var intersection = await tools.CallAsync("civil_plan_intersection", new() { ["primary"] = "AB", ["secondary"] = "AC" }, timeout.Token);
        var launch = await tools.CallAsync("civil_apply_plan", new() { ["plan_id"] = intersection.Text("plan_id"), ["approved"] = true }, timeout.Token);
        Checks.That(launch.Text("status") == "wizard_pending", "queued wizard does not report a created intersection");
        var op = new JsonObject { ["operation_id"] = launch.Text("operation_id") };
        Checks.That((await tools.CallAsync("civil_reconcile", op, timeout.Token)).Text("status") == "wizard_pending",
            "wizard closed without an intersection stays unverified");
        server.State.WizardCompleted = true;
        Checks.That((await tools.CallAsync("civil_reconcile", op, timeout.Token)).Text("status") == "verified" &&
            server.State.Writes == initialWrites + 2, "completed intersection verifies without reopening wizard");
        server.State.TamperReadback = true;
        var tampered = await tools.CallAsync("civil_plan_alignment", roadArgs, timeout.Token);
        var mismatch = await tools.CallAsync("civil_apply_plan", new() { ["plan_id"] = tampered.Text("plan_id"), ["approved"] = true }, timeout.Token);
        Checks.That(mismatch.Text("status") == "verification_failed", "reversed alignment of equal length fails readback");
        await DiscoveryChecks.Run(http: new HttpClient(new HttpClientHandler { UseProxy = false }), server, sessions);
    }
}

internal static class DiscoveryChecks
{
    public static async Task Run(HttpClient http, MockBridgeServer server, string sessions)
    {
        using (http)
        {
            var discovery = new BridgeDiscovery(http, sessions);
            var found = await discovery.FindAsync(Environment.ProcessId, default);
            Checks.That(found.Count == 1, "discovery accepts live matching PID/build/start");
            string sessionFile = Path.Combine(sessions, $"bridge_session_{server.Port}.json");
            var data = JsonData.Object(File.ReadAllText(sessionFile));
            data["BuildId"] = "stale-build"; File.WriteAllText(sessionFile, data.ToJsonString());
            Checks.That((await discovery.FindAsync(Environment.ProcessId, default)).Count == 0, "stale build metadata rejected");
            data["BuildId"] = "fixture-build"; data["StartedUtc"] = "old-start"; File.WriteAllText(sessionFile, data.ToJsonString());
            Checks.That((await discovery.FindAsync(Environment.ProcessId, default)).Count == 0, "PID reuse/start mismatch rejected");
            data["StartedUtc"] = server.Started; File.WriteAllText(sessionFile, data.ToJsonString());
            var dead = new BridgeDiscovery(http, sessions, _ => false);
            int before = server.Requests;
            Checks.That((await dead.FindAsync(null, default)).Count == 0 && server.Requests == before, "dead PID skipped without HTTP request");
        }
    }
}
