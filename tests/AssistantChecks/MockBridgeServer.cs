using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

internal sealed class MockBridgeServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Task _loop;
    private readonly CancellationTokenSource _stop = new();
    public readonly FakeBridge State = new();
    public int Port { get; }
    public int Requests;
    public string Token { get; } = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    public string Started { get; } = DateTimeOffset.UtcNow.ToString("O");

    public MockBridgeServer(string directory)
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start(); Port = ((IPEndPoint)socket.LocalEndpoint).Port; socket.Stop();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/"); _listener.Start();
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, $"bridge_session_{Port}.json"), new JsonObject
        {
            ["Port"] = Port, ["Pid"] = Environment.ProcessId, ["Token"] = Token,
            ["BuildId"] = "fixture-build", ["StartedUtc"] = Started
        }.ToJsonString());
        _loop = LoopAsync();
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (HttpListenerException) when (_stop.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) { break; }
            try
            {
                var response = await HandleAsync(context);
                byte[] bytes = Encoding.UTF8.GetBytes(response.ToJsonString());
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = 500;
                byte[] bytes = Encoding.UTF8.GetBytes(JsonData.Error("fixture_error", ex.Message).ToJsonString());
                await context.Response.OutputStream.WriteAsync(bytes); context.Response.Close();
            }
        }
    }

    private async Task<JsonObject> HandleAsync(HttpListenerContext context)
    {
        Requests++;
        string route = context.Request.Url!.AbsolutePath;
        if (route == "/health") return new()
        {
            ["status"] = "ok", ["pid"] = Environment.ProcessId, ["port"] = Port,
            ["build_id"] = "fixture-build", ["started_utc"] = Started, ["assistant_api"] = 1
        };
        if (context.Request.Headers["Authorization"] != "Bearer " + Token)
        { context.Response.StatusCode = 401; return JsonData.Error("unauthorized", "fixture auth failed"); }
        if (route == "/operation") return await State.OperationAsync(context.Request.QueryString["id"]!, default);
        using var reader = new StreamReader(context.Request.InputStream);
        var payload = JsonData.Object(await reader.ReadToEndAsync());
        if (route == "/assistant/context") return new()
        {
            ["status"] = "ok", ["document_id"] = "doc-A", ["revision"] = State.Revision,
            ["document_name"] = "Synthetic.dwg", ["selected"] = new JsonArray(new JsonObject
                { ["handle"] = "AB", ["name"] = "Thiết kế", ["type"] = "Profile" }),
            ["insertion_units"] = "Meters", ["selection_count"] = 1, ["active"] = true
        };
        return await State.RequestAsync(route, payload, default);
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel(); _listener.Close(); await _loop; _stop.Dispose();
    }
}
