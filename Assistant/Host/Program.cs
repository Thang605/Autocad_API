using Civil3D.Assistant;
using Civil3D.Assistant.Host;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

string settingsPath = Option("--settings") ?? AssistantSettings.DefaultPath;
try
{
    // Đầu nối ACP chỉ chuyển tiếp stdio, không đọc cấu hình, không tạo Bridge riêng.
    if (args is ["--acp-tools", var pipe])
    {
        await AcpToolPipe.RelayAsync(pipe);
        return;
    }
    var settings = AssistantSettings.Load(settingsPath);
    settings.Validate(requireProvider: false);
    using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
    using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    if (args.Contains("--mcp"))
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders(); // stdout is exclusively the MCP transport; never log credentials.
        var bridge = new BridgeClient(http, new BridgeDiscovery(http, Option("--session-directory")));
        builder.Services.AddSingleton(new ToolEngine(bridge, new ProfilePlans(bridge, Option("--journal-directory")), new LibrarySearch(settings)));
        builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<McpTools>();
        await builder.Build().RunAsync();
    }
    else if (args.Contains("--assistant") && int.TryParse(Option("--pid"), out int pid) && pid > 0)
    {
        IChatProvider? provider = settings.Provider == "antigravity" ? null : settings.Provider == "anthropic"
            ? new AnthropicProvider(http, settings)
            : new ChatProvider(http, settings);
        await new AssistantRuntime(settings, settingsPath, pid, http,
            sessionDirectory: Option("--session-directory"),
            journalDirectory: Option("--journal-directory"),
            provider: provider).RunAsync();
    }
    else
    {
        Console.Error.WriteLine("Civil3D.Assistant.Host --mcp [--settings path] | --assistant --pid <acad pid> [--settings path]");
        Environment.ExitCode = 2;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("Không khởi động được trợ lý: " + ex.GetType().Name);
    Environment.ExitCode = 1;
}

string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
