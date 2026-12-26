using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

internal sealed class MockAnthropicHandler : HttpMessageHandler
{
    public readonly Queue<JsonObject> Responses = new();
    public JsonObject? LastRequest;
    public string? LastApiKey;
    public HttpStatusCode Status = HttpStatusCode.OK;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        LastApiKey = request.Headers.Contains("x-api-key") ? request.Headers.GetValues("x-api-key").FirstOrDefault() : null;
        LastRequest = JsonData.Object(await request.Content!.ReadAsStringAsync(ct));
        var body = Responses.Count > 0 ? Responses.Dequeue() : new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "Đã đọc dữ liệu." })
        };
        return new HttpResponseMessage(Status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}

internal static class AnthropicProviderChecks
{
    public static async Task Run()
    {
        using var handler = new MockAnthropicHandler();
        using var http = new HttpClient(handler);
        var settings = new AssistantSettings { Provider = "anthropic", Model = "test-claude" };
        var provider = new AnthropicProvider(http, settings, _ => "TEST_SECRET");

        // Endpoint mặc định + header x-api-key, không dùng Authorization Bearer.
        await provider.CompleteAsync(new(), new(), default);
        Checks.That(handler.LastApiKey == "TEST_SECRET", "anthropic provider sends key via x-api-key");
        Checks.That(handler.LastRequest!.Text("model") == "test-claude" && handler.LastRequest!["max_tokens"] != null,
            "anthropic request carries model and max_tokens");

        // System prompt tách riêng; tool schema OpenAI -> Anthropic.
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = "Bạn là trợ lý Civil 3D." },
            new JsonObject { ["role"] = "user", ["content"] = "Hỏi" },
            new JsonObject { ["role"] = "assistant", ["content"] = "Ghi chú", ["tool_calls"] = new JsonArray(
                new JsonObject { ["id"] = "call_1", ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = "civil_context", ["arguments"] = "{}" } }) },
            new JsonObject { ["role"] = "tool", ["tool_call_id"] = "call_1", ["content"] = "{\"status\":\"ok\"}" }
        };
        var tools = new JsonArray(new JsonObject { ["type"] = "function", ["function"] = new JsonObject
        {
            ["name"] = "civil_context", ["description"] = "Đọc ngữ cảnh",
            ["parameters"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }
        }});
        var answer = await provider.CompleteAsync(messages, tools, default);
        Checks.That(handler.LastRequest!["system"]!.GetValue<string>().StartsWith("Bạn là trợ lý"),
            "anthropic system prompt goes to the system field");
        Checks.That(handler.LastRequest!["tools"]![0]!["input_schema"] != null &&
            handler.LastRequest!["tools"]![0]!["name"]!.GetValue<string>() == "civil_context",
            "openai tool schemas convert to anthropic input_schema");
        var sent = (JsonArray)handler.LastRequest!["messages"]!;
        Checks.That(sent.Count == 3 && sent[0]!["role"]!.GetValue<string>() == "user",
            "system messages are not resent as chat turns");
        Checks.That(sent[1]!["role"]!.GetValue<string>() == "assistant" && sent[1]!["content"] is JsonArray blocks &&
            blocks[0]!["type"]!.GetValue<string>() == "text" && blocks[1]!["type"]!.GetValue<string>() == "tool_use",
            "assistant tool_calls convert to tool_use blocks");

        // Phản hồi tool_use -> tool_calls Chat Completions.
        handler.Responses.Enqueue(new JsonObject
        {
            ["content"] = new JsonArray(
                new JsonObject { ["type"] = "text", ["text"] = "Kiểm tra trước." },
                new JsonObject { ["type"] = "tool_use", ["id"] = "tu_9", ["name"] = "civil_inspect",
                    ["input"] = new JsonObject { ["entity_type"] = "surface" } })
        });
        var converted = await provider.CompleteAsync(new(), new(), default);
        Checks.That(converted.Text("content")!.Contains("Kiểm tra trước") &&
            converted["tool_calls"]![0]!["function"]!["name"]!.GetValue<string>() == "civil_inspect" &&
            converted["tool_calls"]![0]!["id"]!.GetValue<string>() == "tu_9",
            "anthropic tool_use converts back to chat completions tool_calls");

        // thinking chỉ bật ở low/medium/high.
        settings.ReasoningEffort = "high";
        await provider.CompleteAsync(new(), new(), default);
        Checks.That(handler.LastRequest!["thinking"]!["type"]!.GetValue<string>() == "enabled", "high effort enables thinking budget");
        settings.ReasoningEffort = "auto";
        await provider.CompleteAsync(new(), new(), default);
        Checks.That(!handler.LastRequest!.ContainsKey("thinking"), "auto effort leaves thinking off");

        // Lỗi xác thực và endpoint không an toàn.
        handler.Status = HttpStatusCode.Unauthorized;
        await Checks.Throws(() => provider.CompleteAsync(new(), new(), default), "anthropic auth errors surfaced");
        var missing = new AnthropicProvider(http, settings, _ => null);
        settings.Endpoint = "https://provider.invalid/v1/messages";
        await Checks.Throws(() => missing.CompleteAsync(new(), new(), default), "missing remote anthropic key does not send CAD data");
        settings.Endpoint = "http://example.com/v1/messages";
        await Checks.Throws(() => missing.CompleteAsync(new(), new(), default), "unencrypted remote anthropic endpoint rejected");
    }
}
