using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Civil3D.Assistant.Host;

/// <summary>ACP chỉ nhận một đường ống cục bộ tới phiên đã gắn với PID. Không đưa --mcp đầy đủ cho AI.</summary>
internal sealed class AcpToolPipe : IAsyncDisposable
{
    internal const string ServerName = "civil3d_preview";
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly NamedPipeServerStream _stream;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _serving;
    private readonly IAssistantTools _tools;
    private readonly Func<string, JsonObject, CancellationToken, Task<JsonObject>> _call;

    public AcpToolPipe(IAssistantTools tools, Func<string, JsonObject, CancellationToken, Task<JsonObject>> call)
    {
        _tools = tools;
        _call = call;
        _stream = new(PipeName(_id), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _serving = ServeAsync(_stop.Token);
    }

    private static string PipeName(string id) => "Civil3D-ACP-" + Guid.ParseExact(id, "N").ToString("N");

    public JsonObject Descriptor()
    {
        var args = new JsonArray();
        string dll = typeof(AcpToolPipe).Assembly.Location;
        string executable = Path.ChangeExtension(dll, ".exe");
        if (!File.Exists(executable))
        {
            executable = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),
                "..", "..", "..", "dotnet.exe"));
            args.Add(dll);
        }
        args.Add("--acp-tools"); args.Add(_id);
        return new() { ["name"] = ServerName, ["command"] = executable, ["args"] = args, ["env"] = new JsonArray() };
    }

    public static async Task RelayAsync(string id)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName(id), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(10000);
        var input = Console.OpenStandardInput().CopyToAsync(pipe);
        var output = pipe.CopyToAsync(Console.OpenStandardOutput());
        await await Task.WhenAny(input, output);
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        await _stream.WaitForConnectionAsync(ct);
        var handlers = new McpServerHandlers
        {
            ListToolsHandler = async (_, token) => await ListAsync(token),
            CallToolHandler = async (request, token) => await CallAsync(request.Params!, token)
        };
        var transport = new StreamServerTransport(_stream, _stream, ServerName);
        await using var server = McpServer.Create(transport, new McpServerOptions
        {
            ServerInfo = new() { Name = ServerName, Version = "1.0.0" },
            Capabilities = new() { Tools = new() }, Handlers = handlers
        });
        await server.RunAsync(ct);
    }

    private async Task<ListToolsResult> ListAsync(CancellationToken ct)
    {
        var list = new ListToolsResult { Tools = [] };
        foreach (var item in await _tools.SchemasAsync(ct).WaitAsync(ct))
        {
            if (item?["function"] is not JsonObject fn || !Conversation.AllowsTool(fn.Text("name"))) continue;
            list.Tools.Add(new Tool { Name = fn.Text("name"), Description = fn.Text("description"),
                InputSchema = JsonSerializer.SerializeToElement(fn["parameters"]),
                Annotations = new() { ReadOnlyHint = true, DestructiveHint = false } });
        }
        return list;
    }

    private async Task<CallToolResult> CallAsync(CallToolRequestParams request, CancellationToken ct)
    {
        JsonObject value;
        try
        {
            // Không tin danh sách do client lưu hay quyền do mô hình tự khai báo.
            if (!Conversation.AllowsTool(request.Name)) value = JsonData.Error("tool_forbidden", "Không được ghi hoặc đổi phiên.");
            else
            {
                var args = JsonSerializer.SerializeToNode(request.Arguments) as JsonObject ?? new();
                value = await _call(request.Name, args, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { value = JsonData.Error("tool_failed", "Không thực hiện được công cụ Civil 3D. Kiểm tra kết nối và tham số."); }
        return new() { IsError = value.Text("status") == "error", Content = [new TextContentBlock { Text = value.ToJsonString() }] };
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _stream.Dispose();
        try { await _serving; }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException) { }
        finally { _stop.Dispose(); }
    }
}
