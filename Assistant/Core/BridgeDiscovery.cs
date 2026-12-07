using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

// Never serialize this type: pairing tokens stay in the local transport.
public sealed class BridgeSession
{
    public int Port { get; init; }
    public int Pid { get; init; }
    public string BuildId { get; init; } = "";
    internal string Token { get; init; } = "";
    public string StartedUtc { get; init; } = "";
    public JsonObject PublicInfo() => new()
        { ["port"] = Port, ["pid"] = Pid, ["build_id"] = BuildId, ["started_utc"] = StartedUtc };
}

public sealed class BridgeDiscovery(HttpClient http, string? directory = null, Func<int, bool>? isAlive = null)
{
    public static string SessionDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Civil3D_Tools_MCP");

    public async Task<IReadOnlyList<BridgeSession>> FindAsync(int? requiredPid, CancellationToken ct)
    {
        string folder = directory ?? SessionDirectory;
        var sessions = new List<BridgeSession>();
        if (!Directory.Exists(folder)) return sessions;
        foreach (string path in Directory.EnumerateFiles(folder, "bridge_session_*.json").Take(64))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (new FileInfo(path).Length > 32768) continue;
                var data = JsonData.Object(await File.ReadAllTextAsync(path, ct));
                int pid = (int)data.Number("Pid"), port = (int)data.Number("Port");
                if (port is < 1 or > 65535 || (requiredPid.HasValue && pid != requiredPid)) continue;
                if (!(isAlive ?? ProcessAlive)(pid)) continue;
                var session = new BridgeSession
                {
                    Pid = pid, Port = port, BuildId = data.Text("BuildId"),
                    Token = data.Text("Token"), StartedUtc = data.Text("StartedUtc")
                };
                if (session.Token.Length < 32 || session.StartedUtc.Length == 0) continue;
                if (await CheckAsync(session, ct)) sessions.Add(session);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Text.Json.JsonException or HttpRequestException or InvalidOperationException or FormatException) { }
        }
        return sessions;
    }

    public async Task<bool> CheckAsync(BridgeSession session, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        using var response = await http.GetAsync($"http://127.0.0.1:{session.Port}/health", timeout.Token);
        if (!response.IsSuccessStatusCode) return false;
        var health = JsonData.Object(await response.Content.ReadAsStringAsync(timeout.Token));
        return health.Text("status") == "ok" && health.Number("pid") == session.Pid &&
            health.Number("port") == session.Port && health.Text("build_id") == session.BuildId &&
            health.Text("started_utc") == session.StartedUtc && health["assistant_api"]?.GetValue<int>() == 1;
    }

    private static bool ProcessAlive(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }
}
