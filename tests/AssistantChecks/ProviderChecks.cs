using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

internal sealed class MockProviderHandler : HttpMessageHandler
{
    public readonly Queue<JsonObject> Answers = new();
    public JsonObject? LastRequest;
    public string? LastAuthorization;
    public HttpStatusCode Status = HttpStatusCode.OK;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        LastAuthorization = request.Headers.Authorization?.ToString();
        LastRequest = JsonData.Object(await request.Content!.ReadAsStringAsync(ct));
        var body = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] =
            Answers.Count > 0 ? Answers.Dequeue() : new JsonObject { ["role"] = "assistant", ["content"] = "Đã đọc dữ liệu." } }) };
        return new HttpResponseMessage(Status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    public static JsonObject Tool(string name, JsonObject arguments, string id) => new()
    {
        ["role"] = "assistant", ["content"] = "Tôi sẽ đọc ngữ cảnh và lập kế hoạch để bạn xem.",
        ["tool_calls"] = new JsonArray(new JsonObject { ["id"] = id, ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = name, ["arguments"] = arguments.ToJsonString() } })
    };
}

internal static class ProviderChecks
{
    public static async Task Run()
    {
        using var handler = new MockProviderHandler();
        using var http = new HttpClient(handler);
        var settings = new AssistantSettings { Endpoint = "https://provider.invalid/v1/chat/completions", Model = "test-model" };
        var provider = new ChatProvider(http, settings, _ => "TEST_SECRET");
        await provider.CompleteAsync(new(), new(), default);
        Checks.That(handler.LastAuthorization == "Bearer TEST_SECRET", "provider receives configured key only via authorization");
        Checks.That(handler.LastRequest!.Text("reasoning_effort") == "medium", "new settings use medium in the actual provider request");
        foreach (string automatic in new[] { "", "auto" })
        {
            settings.ReasoningEffort = automatic;
            await provider.CompleteAsync(new(), new(), default);
            Checks.That(!handler.LastRequest!.ContainsKey("reasoning_effort"), "explicit automatic reasoning leaves provider default unchanged");
        }
        Checks.That(handler.LastRequest!["stream"]!.GetValue<bool>() == false,
            "nonstreaming is explicit so 9Router returns a single JSON completion");
        settings.ReasoningEffort = "max";
        await provider.CompleteAsync(new(), new(), default);
        Checks.That(handler.LastRequest!.Text("reasoning_effort") == "max", "Max reaches the actual HTTP request body");
        var targets = new List<EnvironmentVariableTarget>();
        string? inherited = ApiKeyEnvironment.Read("TEST_KEY", (_, target) =>
        { targets.Add(target); return target == EnvironmentVariableTarget.Process ? "PROCESS_KEY" : "USER_KEY"; });
        Checks.That(inherited == "PROCESS_KEY" && targets.Count == 1, "explicit process key takes precedence over persisted user key");
        if (OperatingSystem.IsWindows())
            Checks.That(ApiKeyEnvironment.Read("TEST_KEY", (_, target) => target == EnvironmentVariableTarget.User ? "USER_KEY" : null) == "USER_KEY",
                "host can read new user key without restarting an older CAD process");
        Checks.That(handler.LastRequest!.Text("model") == "test-model" &&
            handler.LastRequest!["parallel_tool_calls"]!.GetValue<bool>() == false, "provider receives model and sequential tool calling request");
        handler.Status = HttpStatusCode.Unauthorized;
        await Checks.Throws(() => provider.CompleteAsync(new(), new(), default), "provider authentication errors are surfaced");
        var missing = new ChatProvider(http, settings, _ => null);
        await Checks.Throws(() => missing.CompleteAsync(new(), new(), default), "missing remote API key does not send CAD data");
        settings.Endpoint = "http://example.com/chat";
        await Checks.Throws(() => provider.CompleteAsync(new(), new(), default), "unencrypted remote endpoint rejected");
    }
}
