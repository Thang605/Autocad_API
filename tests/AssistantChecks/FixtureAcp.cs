using Civil3D.Assistant;
using Civil3D.Assistant.Host;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Tiến trình thay thế CLI chỉ trong bộ kiểm thử. MCP, đường ống, Host và giao thức đều chạy thật.
internal static class FixtureAcp
{
    static async Task<JsonObject> Read() => JsonData.Object(await Console.In.ReadLineAsync() ?? throw new EndOfStreamException());
    static void Reply(JsonObject request, JsonObject result) => Console.WriteLine(new JsonObject
        { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["result"] = result }.ToJsonString());
    static void Require(bool ok) { if (!ok) throw new InvalidOperationException("Sai hợp đồng ACP"); }
    static void Chunk(string text, string session = "current", string kind = "agent_message_chunk") => Console.WriteLine(new JsonObject
    {
        ["jsonrpc"] = "2.0", ["method"] = "session/update", ["params"] = new JsonObject { ["sessionId"] = session,
            ["update"] = new JsonObject { ["sessionUpdate"] = kind, ["content"] = new JsonObject { ["type"] = "text", ["text"] = text } } }
    }.ToJsonString());

    public static async Task RunAsync()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        var init = await Read(); Require(init.Text("method") == "initialize" && init["params"]!.AsObject().Number("protocolVersion") == 1);
        Reply(init, new() { ["protocolVersion"] = 1, ["agentCapabilities"] = new JsonObject() });
        var create = await Read(); Require(create.Text("method") == "session/new");
        var spec = create["params"]!["mcpServers"]!.AsArray().Single()!.AsObject();
        var start = new ProcessStartInfo(spec.Text("command")) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in spec["args"]!.AsArray()) start.ArgumentList.Add(arg!.GetValue<string>());
        Require(start.ArgumentList.Contains("--acp-tools") && !start.ArgumentList.Contains("--mcp"));
        using var child = Process.Start(start)!;
        var transport = new StreamClientTransport(child.StandardInput.BaseStream, child.StandardOutput.BaseStream);
        await using var tools = new McpConnection(await McpClient.CreateAsync(transport), child);
        var schema = await tools.SchemasAsync(default);
        var names = schema.Select(entry => entry!["function"]!["name"]!.GetValue<string>()).ToArray();
        Require(names.Length == 13 && names.Contains("civil_profile_catalog") && names.Contains("civil_plan_profile_redraw") &&
            !names.Contains("civil_apply_plan") && !names.Contains("civil_connect"));
        Reply(create, new() { ["sessionId"] = "current" });
        int turns = 0;
        while (await Console.In.ReadLineAsync() is { } line)
        {
            var prompt = JsonData.Object(line);
            if (prompt.Text("method") == "session/cancel") return;
            Require(prompt.Text("method") == "session/prompt" && prompt["params"]!["sessionId"]!.GetValue<string>() == "current");
            string text = prompt["params"]!["prompt"]![0]!["text"]!.GetValue<string>();
            if (text.Contains("Chờ hủy")) continue;
            if (text.Contains("Kiểm tra Surface chậm"))
            {
                await tools.CallAsync("civil_surface_check", new(), default);
                continue;
            }
            if (text.Contains("CLI không phản hồi"))
            {
                await Task.Delay(TimeSpan.FromSeconds(12));
                return;
            }
            if (text.Contains("Cần đăng nhập"))
            {
                Console.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = prompt["id"]!.DeepClone(),
                    ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "sensitive" } }.ToJsonString());
                continue;
            }
            if (text.Contains("Thử lại")) Require(turns == 1 && text.Contains("cancelled"));
            if (text.Contains("Phiên mới")) Require(turns == 0);
            turns++;
            Console.WriteLine("""{"jsonrpc":"2.0","method":"session/request_permission","id":"ext","params":{"sessionId":"current","toolCall":{"kind":"execute","title":"run_command"},"options":[{"optionId":"all","kind":"allow_always"}]}}""");
            Require((await Read())["result"]!["outcome"]!["outcome"]!.GetValue<string>() == "cancelled");
            if (!text.Contains("Phiên mới"))
            {
                foreach (string title in new[] { "Run mcp_civil3d_preview_civil_apply_plan", "Run mcp_civil3d_preview_other_civil_profile", "Run mcp_civil3d_preview_civil_profile" })
                {
                    Console.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = "tool", ["method"] = "session/request_permission",
                        ["params"] = new JsonObject { ["sessionId"] = "current", ["toolCall"] = new JsonObject { ["kind"] = "other", ["title"] = title },
                            ["options"] = JsonNode.Parse("""[{"optionId":"once","kind":"allow_once"},{"optionId":"all","kind":"allow_always"}]""") }
                    }.ToJsonString());
                    var outcome = (await Read())["result"]!["outcome"]!.AsObject();
                    bool shouldAllow = title == "Run mcp_civil3d_preview_civil_profile" &&
                        (turns == 1 || text.Contains("Ghi nhớ phiên"));
                    Require(shouldAllow ? outcome.Text("optionId") == "once" : outcome.Text("outcome") == "cancelled");
                }
            }
            var forbidden = await tools.CallAsync("civil_apply_plan", new() { ["approved"] = true }, default);
            Require(forbidden.Text("status") == "error");
            if (!text.Contains("Phiên mới"))
            {
                var plan = await tools.CallAsync("civil_plan_profile_shift", new() { ["handle"] = "AB", ["delta"] = 0.25 }, default);
                Require(plan.Text("status") == "awaiting_approval");
                Require((await tools.CallAsync("civil_context", new(), default)).Text("status") == "error");
            }
            Chunk("nội bộ", "other"); Chunk("nội bộ", kind: "agent_thought_chunk"); Chunk("Đã xem "); Chunk("trước");
            Reply(prompt, new() { ["stopReason"] = "end_turn" });
        }
    }
}
