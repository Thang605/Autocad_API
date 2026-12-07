using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;
using Civil3D.Assistant.Host;

internal static class RuntimeChecks
{
    public static async Task Run(string root, string? apphost = null)
    {
        string sessions = Path.Combine(root, "sessions"), journal = Path.Combine(root, "journal");
        await using var bridge = new MockBridgeServer(sessions);
        using var listener = new HttpListener();
        using var reserve = new TcpListener(IPAddress.Loopback, 0);
        reserve.Start(); int port = ((IPEndPoint)reserve.LocalEndpoint).Port; reserve.Stop();
        string endpoint = $"http://127.0.0.1:{port}/v1/chat/completions";
        listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        string config = Path.Combine(root, "settings.json");
        new AssistantSettings { Endpoint = endpoint, Model = "synthetic-model" }.Save(config);
        int providerRequests = 0;
        Task provider = Task.Run(async () =>
        {
            var request = await listener.GetContextAsync(); providerRequests++;
            using var reader = new StreamReader(request.Request.InputStream);
            var body = JsonData.Object(await reader.ReadToEndAsync());
            Checks.That(body.Text("model") == "synthetic-model", "standalone runtime calls configured HTTP provider");
            Checks.That(body.Text("reasoning_effort") == "high", "UI effort override reaches provider through standalone host");
            var message = MockProviderHandler.Tool("civil_plan_profile_shift", new() { ["handle"] = "AB", ["delta"] = 0.5 }, "full-runtime-plan");
            var response = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = message }) };
            byte[] data = Encoding.UTF8.GetBytes(response.ToJsonString());
            request.Response.ContentType = "application/json";
            await request.Response.OutputStream.WriteAsync(data); request.Response.Close();
        });
        var start = new ProcessStartInfo(apphost ?? "dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        if (apphost == null) start.ArgumentList.Add(typeof(McpTools).Assembly.Location);
        foreach (string arg in new[] { "--assistant", "--pid", Environment.ProcessId.ToString(),
            "--settings", config, "--session-directory", sessions, "--journal-directory", journal }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        try
        {
            await process.StandardInput.WriteLineAsync("{\"action\":\"connect\"}"); await process.StandardInput.FlushAsync();
            var events = await ReadUntilIdle(process, timeout.Token);
            Checks.That(events.Any(e => e.Text("type") == "connection" && e["result"]!["status"]!.GetValue<string>() == "ok") && providerRequests == 0,
                "standalone UI protocol connects through child MCP without invoking AI");
            await process.StandardInput.WriteLineAsync("{\"action\":\"chat\",\"text\":\"Nâng trắc dọc 0,5 đơn vị\",\"reasoning_effort\":\"high\"}"); await process.StandardInput.FlushAsync();
            events = await ReadUntilIdle(process, timeout.Token);
            Checks.That(events.Any(e => e.Text("type") == "approval") && bridge.State.Writes == 0,
                "real assistant process returns preview over UI stdio before mutation");
            await process.StandardInput.WriteLineAsync("{\"action\":\"approve\"}"); await process.StandardInput.FlushAsync();
            events = await ReadUntilIdle(process, timeout.Token);
            Checks.That(events.Any(e => e.Text("type") == "result" && e["result"]!["status"]!.GetValue<string>() == "verified") && bridge.State.Writes == 1,
                "full process pipeline approves once and returns verified result");
            process.StandardInput.Close(); await process.WaitForExitAsync(timeout.Token);
            Checks.That(process.ExitCode == 0 && (await errors).Length == 0, "assistant and MCP child shut down cleanly without stderr output");
            await provider;
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); listener.Close(); }
    }

    private static async Task<List<JsonObject>> ReadUntilIdle(Process process, CancellationToken ct)
    {
        var events = new List<JsonObject>();
        while (true)
        {
            string line = await process.StandardOutput.ReadLineAsync(ct) ?? throw new Exception("Assistant exited before result.");
            var item = JsonData.Object(line); events.Add(item);
            if (item.Text("type") == "error") throw new Exception(item.Text("text"));
            if (item.Text("type") == "busy" && item["value"]!.GetValue<bool>() == false) return events;
        }
    }
}
