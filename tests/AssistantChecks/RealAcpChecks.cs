using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

/// <summary>Chỉ bật bằng --real-acp. Dùng một lượt CLI thật, không truy cập bản vẽ, cấu hình hay thư viện thật.</summary>
internal static class RealAcpChecks
{
    public static async Task Run(string root, string host, bool testProfile)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(110));
        var ct = timeout.Token;
        Checks.That(await AntigravityCli.IsLoggedInAsync(ct), "CLI đã đăng nhập");
        string sessions = Path.Combine(root, "sessions"), config = Path.Combine(root, "settings.json");
        await using var bridge = new MockBridgeServer(sessions);
        new AssistantSettings { Provider = "antigravity", ProviderTimeoutSeconds = 90 }.Save(config);
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "--assistant", "--pid", Environment.ProcessId.ToString(), "--settings", config,
                "--session-directory", sessions, "--journal-directory", Path.Combine(root, "journal") }
        };
        using var child = Process.Start(start)!;
        var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        try
        {
            bool read = false, answer = false;
            await child.StandardInput.WriteLineAsync(new JsonObject { ["action"] = "chat", ["text"] = !testProfile ? "Đây là bài thử chat. Không gọi công cụ nào. Chỉ trả lời đúng: Kết nối thành công" :
                "Bài thử trên dữ liệu giả. Chỉ dùng công cụ civil_profile của civil3d_preview đúng một lần để đọc Handle AB. Nếu không có thì dừng. Không dùng công cụ khác. Trả lời ngắn gọn số PVI; không sửa gì." }.ToJsonString());
            await child.StandardInput.FlushAsync(ct);
            while (await child.StandardOutput.ReadLineAsync(ct) is { } line)
            {
                var e = JsonData.Object(line);
                switch (e.Text("type"))
                {
                    case "error": throw new InvalidOperationException(e.Text("text"));
                    case "acp_permission":
                        bool allow = false;
                        if (testProfile && !Console.IsInputRedirected && e.Text("text") == "Run mcp_civil3d_preview_civil_profile")
                        {
                            Console.WriteLine("Cho phép đọc một lần Profile AB trên dữ liệu giả? Gõ CO để đồng ý.");
                            allow = await Console.In.ReadLineAsync(ct) == "CO";
                        }
                        await child.StandardInput.WriteLineAsync(new JsonObject { ["action"] = "acp_permission", ["id"] = e.Text("id"), ["allow"] = allow }.ToJsonString());
                        await child.StandardInput.FlushAsync(ct);
                        break;
                    case "tool_result": read |= e.Text("tool") == "civil_profile" && e["result"]!.AsObject().Text("status") == "ok"; break;
                    case "message": answer |= testProfile ? e.Text("text").Length > 0 : e.Text("text").Contains("Kết nối thành công", StringComparison.OrdinalIgnoreCase); break;
                }
                if (e.Text("type") == "busy" && !e["value"]!.GetValue<bool>()) break;
            }
            Checks.That(answer, "Host đóng gói nhận câu trả lời ACP thật");
            Checks.That(bridge.State.Writes == 0, "Không gọi ghi");
            if (testProfile) Checks.That(read, "Antigravity đọc Profile giả qua MCP đã gắn phiên");
        }
        finally
        {
            child.StandardInput.Close();
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await child.WaitForExitAsync(stop.Token); await errors.WaitAsync(stop.Token); }
            catch (OperationCanceledException) { if (!child.HasExited) child.Kill(entireProcessTree: true); }
        }
    }
}
