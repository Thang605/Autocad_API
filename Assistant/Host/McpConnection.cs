using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Civil3D.Assistant.Host;

public sealed class McpConnection(McpClient client, Process? process = null) : IAssistantTools, IAsyncDisposable
{
    public static async Task<McpConnection> StartAsync(string settingsPath, CancellationToken ct,
        string? sessionDirectory = null, string? journalDirectory = null)
    {
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Không tìm thấy host runtime.");
        var arguments = new List<string>();
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            arguments.Add(Assembly.GetExecutingAssembly().Location);
        arguments.AddRange(["--mcp", "--settings", settingsPath]);
        if (sessionDirectory != null) arguments.AddRange(["--session-directory", sessionDirectory]);
        if (journalDirectory != null) arguments.AddRange(["--journal-directory", journalDirectory]);
        // SDK StdioClientTransport wraps Windows commands in cmd.exe. Use native
        // ArgumentList + SDK stream transport so paths with spaces/& cannot be reinterpreted.
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        Process child = Process.Start(start) ?? throw new InvalidOperationException("Không mở được MCP server.");
        _ = child.StandardError.ReadToEndAsync();
        try
        {
            var transport = new StreamClientTransport(child.StandardInput.BaseStream, child.StandardOutput.BaseStream);
            return new(await McpClient.CreateAsync(transport, cancellationToken: ct), child);
        }
        catch
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            child.Dispose(); throw;
        }
    }

    public async Task<JsonArray> SchemasAsync(CancellationToken ct)
    {
        var schemas = new JsonArray();
        foreach (var tool in await client.ListToolsAsync(cancellationToken: ct))
            schemas.Add(new JsonObject { ["type"] = "function", ["function"] = new JsonObject
                { ["name"] = tool.Name, ["description"] = tool.Description,
                    ["parameters"] = JsonNode.Parse(tool.JsonSchema.GetRawText()) } });
        return schemas;
    }

    public async Task<JsonObject> CallAsync(string name, JsonObject args, CancellationToken ct)
    {
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object?>>(args.ToJsonString())!;
        var result = await client.CallToolAsync(name, parameters, cancellationToken: ct);
        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        if (result.IsError == true) return JsonData.Error("mcp_error", text);
        return JsonData.Object(text);
    }

    public async ValueTask DisposeAsync()
    {
        await client.DisposeAsync();
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                process.StandardInput.Close();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            }
        }
        finally { process.Dispose(); }
    }
}
