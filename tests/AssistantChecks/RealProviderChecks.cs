using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

/// <summary>Explicit opt-in: real configured AI, isolated synthetic CAD only; never opens audio devices.</summary>
internal static class RealProviderChecks
{
    public static async Task Run(string root, string hostPath)
    {
        Directory.CreateDirectory(root);
        var settings = AssistantSettings.Load(); settings.Validate();
        if (new Uri(settings.Endpoint).Host != "127.0.0.1" || new Uri(settings.Endpoint).Port != 20128)
            throw new InvalidOperationException("This opt-in check expects the authorized local 9Router endpoint.");
        if (settings.ReasoningEffort != "max") throw new InvalidOperationException("Max reasoning is not configured.");
        string endpoint = settings.Endpoint, sessions = Path.Combine(root, "sessions");
        await using var bridge = new MockBridgeServer(sessions);
        using var relay = new HttpListener();
        using var reserve = new TcpListener(IPAddress.Loopback, 0);
        reserve.Start(); int port = ((IPEndPoint)reserve.LocalEndpoint).Port; reserve.Stop();
        relay.Prefixes.Add($"http://127.0.0.1:{port}/"); relay.Start();
        settings.Endpoint = $"http://127.0.0.1:{port}/v1/chat/completions";
        settings.Voice.Enabled = false;
        string config = Path.Combine(root, "settings.json"); settings.Save(config);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            { Timeout = Timeout.InfiniteTimeSpan };
        int requests = 0;
        Task forward = Task.Run(async () =>
        {
            while (!timeout.IsCancellationRequested)
            {
                HttpListenerContext incoming;
                try { incoming = await relay.GetContextAsync().WaitAsync(timeout.Token); }
                catch (Exception) when (!relay.IsListening || timeout.IsCancellationRequested) { break; }
                using var reader = new StreamReader(incoming.Request.InputStream);
                string body = await reader.ReadToEndAsync(timeout.Token);
                var json = JsonData.Object(body);
                Checks.That(json.Text("reasoning_effort") == "max", "actual inference request forwards Max to 9Router");
                Checks.That(!json["tools"]!.AsArray().Any(x => x!["function"]!["name"]!.GetValue<string>() == "civil_apply_plan"),
                    "real model receives no write tool");
                requests++;
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                    { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                request.Headers.TryAddWithoutValidation("Authorization", incoming.Request.Headers["Authorization"]);
                using var response = await http.SendAsync(request, timeout.Token);
                byte[] data = await response.Content.ReadAsByteArrayAsync(timeout.Token);
                incoming.Response.StatusCode = (int)response.StatusCode;
                incoming.Response.ContentType = "application/json";
                await incoming.Response.OutputStream.WriteAsync(data, timeout.Token); incoming.Response.Close();
                if (response.IsSuccessStatusCode)
                {
                    string payload = Encoding.UTF8.GetString(data);
                    try { Console.WriteLine("Provider-reported model: " + JsonData.Object(payload).Text("model")); }
                    catch (System.Text.Json.JsonException)
                    { Console.WriteLine($"Provider response is not pure JSON: media={response.Content.Headers.ContentType?.MediaType}, bytes={data.Length}, endsSseDone={payload.TrimEnd().EndsWith("data: [DONE]")}"); }
                }
            }
        });
        string copied = Path.Combine(root, "isolated-host");
        foreach (string source in Directory.EnumerateFiles(Path.GetDirectoryName(hostPath)!, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(copied, Path.GetRelativePath(Path.GetDirectoryName(hostPath)!, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(source, target);
        }
        var start = new ProcessStartInfo(Path.Combine(copied, Path.GetFileName(hostPath)))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in new[] { "--assistant", "--pid", Environment.ProcessId.ToString(), "--settings", config,
            "--session-directory", sessions, "--journal-directory", Path.Combine(root, "journal") }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        try
        {
            await Send("connect");
            var events = await ReadIdle();
            Checks.That(events.Any(x => x.Text("type") == "connection") && requests == 0, "synthetic session connects without AI");
            await Send("chat", "Đây là dữ liệu thử nghiệm. Hãy đọc Profile AB đang chọn rồi lập kế hoạch nâng toàn bộ PVI thêm 0,5 đơn vị bản vẽ. Cho tôi xem trước để duyệt.");
            events = await ReadIdle();
            Checks.That(events.Any(x => x.Text("type") == "approval") && bridge.State.Writes == 0,
                "real AI calls MCP to prepare preview and performs zero writes before approval");
            await Send("approve"); events = await ReadIdle();
            var result = events.Single(x => x.Text("type") == "result")["result"]!.AsObject();
            Checks.That(result.Text("status") == "verified" && result.Number("verified_pvi_count") == 3 && bridge.State.Writes == 1,
                "real AI plan is approved once and all three synthetic PVI are independently verified");
            Checks.That(bridge.State.Profile["pvis"]![1]!["elevation"]!.GetValue<double>() == 20.5,
                "actual delta matches requested half unit");
            process.StandardInput.Close(); await process.WaitForExitAsync(timeout.Token);
            Checks.That(process.ExitCode == 0 && (await errors).Length == 0, "real-provider pipeline exits cleanly");
            Console.WriteLine($"REAL PROVIDER RESULT: {requests} inference requests; Max sent; one synthetic write; no live CAD or audio.");
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            timeout.Cancel(); relay.Close(); await forward;
        }

        async Task Send(string action, string? text = null)
        { await process.StandardInput.WriteLineAsync(new JsonObject { ["action"] = action, ["text"] = text }.ToJsonString()); await process.StandardInput.FlushAsync(); }
        async Task<List<JsonObject>> ReadIdle()
        {
            var events = new List<JsonObject>();
            while (true)
            {
                string line = await process.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new Exception("Host exited before result.");
                var item = JsonData.Object(line); events.Add(item);
                if (item.Text("type") == "error") throw new Exception(item.Text("text"));
                if (item.Text("type") == "busy" && item["value"]!.GetValue<bool>() == false) return events;
            }
        }
    }
}
