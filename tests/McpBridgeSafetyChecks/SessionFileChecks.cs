using System.Text.Json;
using MyFirstProject.Shared.Mcp;

internal static class SessionFileChecks
{
    public static void Run(string tempRoot, Action<bool, string> Check)
    {
        string tok1 = McpBridgePolicy.GenerateSessionToken();
        string tok2 = McpBridgePolicy.GenerateSessionToken();
        // WriteSessionFile / DeleteOwnedSessionFileSafe
        string fakeAppData = Path.Combine(tempRoot, "LocalAppData");
        int testPort = 18999;
        var meta = new McpSessionMetadata
        {
            Port = testPort,
            Pid = 12345,
            Token = tok1,
            BuildId = "build-abc-1",
            AssemblyVersion = "4.0.0.0",
            AccessMode = McpAccessMode.SafeWrite.ToString(),
            RequireDestructiveConfirmation = true,
            StartedUtc = DateTime.UtcNow.ToString("O")
        };
        McpBridgePolicy.WriteSessionFile(meta, fakeAppData);
        string sessionPath = McpBridgePolicy.GetSessionFilePath(testPort, fakeAppData);
        Check(File.Exists(sessionPath), "WriteSessionFile tạo đúng file phiên");
        var parsedMeta = JsonSerializer.Deserialize<McpSessionMetadata>(File.ReadAllText(sessionPath));
        Check(parsedMeta != null && parsedMeta.Token == tok1 && parsedMeta.BuildId == "build-abc-1" &&
              parsedMeta.Port == testPort && parsedMeta.RequireDestructiveConfirmation,
            "WriteSessionFile ghi đầy đủ metadata JSON hợp lệ");

        meta.Token = tok2;
        McpBridgePolicy.WriteSessionFile(meta, fakeAppData);
        var parsedMeta2 = JsonSerializer.Deserialize<McpSessionMetadata>(File.ReadAllText(sessionPath));
        Check(parsedMeta2 != null && parsedMeta2.Token == tok2, "WriteSessionFile ghi đè nguyên tử khi đổi token");

        Check(McpBridgePolicy.OwnsSessionFile(meta, fakeAppData), "Phiên khớp sau đổi token");
        Check(!McpBridgePolicy.OwnsSessionFile(parsedMeta!, fakeAppData), "Khóa cũ không còn hợp lệ");
        McpBridgePolicy.DeleteOwnedSessionFileSafe(parsedMeta!, fakeAppData);
        Check(File.Exists(sessionPath), "Phiên cũ không xóa phiên sau đổi khóa");
        foreach (var field in new[] { "Pid", "Port", "BuildId", "StartedUtc" })
        {
            var stale = JsonSerializer.Deserialize<McpSessionMetadata>(File.ReadAllText(sessionPath))!;
            switch (field)
            {
                case "Pid": stale.Pid++; break;
                case "Port": stale.Port++; break;
                case "BuildId": stale.BuildId += "-other"; break;
                case "StartedUtc": stale.StartedUtc = "older"; break;
            }
            McpBridgePolicy.DeleteOwnedSessionFileSafe(stale, fakeAppData);
            Check(!McpBridgePolicy.OwnsSessionFile(stale, fakeAppData) && File.Exists(sessionPath),
                $"Không xóa tệp của phiên khác: {field}");
        }
        File.WriteAllText(sessionPath, "{");
        McpBridgePolicy.DeleteOwnedSessionFileSafe(meta, fakeAppData);
        Check(File.Exists(sessionPath) && !McpBridgePolicy.OwnsSessionFile(meta, fakeAppData),
            "Tệp phiên hỏng: không dùng, không xóa mù");
        McpBridgePolicy.WriteSessionFile(meta, fakeAppData);
        McpBridgePolicy.DeleteOwnedSessionFileSafe(meta, fakeAppData);
        Check(!File.Exists(sessionPath), "Chủ phiên được xóa đúng tệp khi dừng");
        McpBridgePolicy.DeleteOwnedSessionFileSafe(meta, fakeAppData);
        Check(!McpBridgePolicy.OwnsSessionFile(meta, fakeAppData), "Dừng lặp không tạo tệp");
    }
}
