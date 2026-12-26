using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

/// <summary>Anthropic Messages API (Claude). Chuyển đổi lịch sử Chat Completions sang định dạng Anthropic.</summary>
public sealed class AnthropicProvider(HttpClient http, AssistantSettings settings, Func<string, string?>? environment = null) : IChatProvider
{
    public async Task<JsonObject> CompleteAsync(JsonArray messages, JsonArray tools, CancellationToken ct)
    {
        settings.Validate(requireProvider: false); // Endpoint rỗng = dùng mặc định api.anthropic.com
        string key = environment != null ? environment(settings.ApiKeyEnvironmentVariable) ?? ""
            : ApiKeyEnvironment.Read(settings.ApiKeyEnvironmentVariable) ?? "";
        Uri endpoint = new(string.IsNullOrEmpty(settings.Endpoint) ? "https://api.anthropic.com/v1/messages" : settings.Endpoint);
        if (!endpoint.IsLoopback && string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Chưa có API key trong biến môi trường " + settings.ApiKeyEnvironmentVariable + ".");
        // Tách system prompt và chuyển lịch sử: tool messages -> user tool_result blocks.
        string? system = null;
        var converted = new JsonArray();
        foreach (var node in messages)
        {
            var msg = (JsonObject)node!.DeepClone();
            if (msg.Text("role") == "system") { system = msg.Text("content"); continue; }
            if (msg.Text("role") == "tool")
            {
                converted.Add(new JsonObject { ["role"] = "user", ["content"] = new JsonArray
                {
                    new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = msg.Text("tool_call_id"),
                        ["content"] = msg.Text("content") }
                }});
                continue;
            }
            if (msg.Text("role") == "assistant" && msg["tool_calls"] is JsonArray calls)
            {
                var blocks = new JsonArray();
                if (msg["content"] is JsonValue v && v.TryGetValue<string>(out string? prose) && prose.Length > 0)
                    blocks.Add(new JsonObject { ["type"] = "text", ["text"] = prose });
                foreach (var call in calls.OfType<JsonObject>())
                {
                    var function = (JsonObject)call["function"]!;
                    blocks.Add(new JsonObject { ["type"] = "tool_use", ["id"] = call.Text("id"),
                        ["name"] = function.Text("name"), ["input"] = JsonData.Object(function.Text("arguments")) });
                }
                msg["content"] = blocks;
            }
            converted.Add(msg);
        }
        var body = new JsonObject
        {
            ["model"] = settings.Model,
            ["max_tokens"] = 8192,
            ["messages"] = converted,
            ["tools"] = ConvertTools(tools),
            ["stream"] = false
        };
        if (system != null) body["system"] = system;
        if (settings.ReasoningEffort is "low" or "medium" or "high")
            body["thinking"] = new JsonObject { ["type"] = "enabled",
                ["budget_tokens"] = settings.ReasoningEffort == "low" ? 2048 : settings.ReasoningEffort == "medium" ? 8192 : 16384 };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", "2023-06-01");
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.ProviderTimeoutSeconds));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Anthropic trả HTTP {(int)response.StatusCode}. Kiểm tra API key, model và endpoint.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + count > 1024 * 1024) throw new InvalidOperationException("Phản hồi AI vượt giới hạn 1 MiB.");
            buffer.Write(chunk, 0, count);
        }
        return ToChatMessage(JsonData.Object(Encoding.UTF8.GetString(buffer.ToArray())));
    }

    /// <summary>Đổi tool schema OpenAI (function) sang Anthropic {name, description, input_schema}.</summary>
    internal static JsonArray ConvertTools(JsonArray tools)
    {
        var result = new JsonArray();
        foreach (var node in tools)
        {
            if (node?["function"] is not JsonObject function) continue;
            result.Add(new JsonObject
            {
                ["name"] = function.Text("name"),
                ["description"] = function.Text("description"),
                ["input_schema"] = function["parameters"]?.DeepClone() ?? new JsonObject { ["type"] = "object" }
            });
        }
        return result;
    }

    /// <summary>Đổi phản hồi Anthropic về message Chat Completions để Conversation dùng lại nguyên trạng.</summary>
    internal static JsonObject ToChatMessage(JsonObject response)
    {
        if (response.Text("type") == "error")
            throw new InvalidOperationException("Anthropic lỗi: " + (response["error"]?["message"]?.GetValue<string>() ?? "không rõ"));
        var content = response["content"] as JsonArray ?? throw new InvalidOperationException("Anthropic trả phản hồi không có content.");
        var text = new StringBuilder();
        var calls = new JsonArray(); int index = 0;
        foreach (var block in content.OfType<JsonObject>())
        {
            if (block.Text("type") == "text") text.AppendLine(block.Text("text"));
            else if (block.Text("type") == "tool_use")
            {
                if (++index > 4) throw new InvalidOperationException("Provider yêu cầu quá nhiều công cụ trong một bước.");
                calls.Add(new JsonObject
                {
                    ["id"] = block.Text("id"),
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = block.Text("name"),
                        ["arguments"] = block["input"]?.ToJsonString() ?? "{}" }
                });
            }
        }
        var message = new JsonObject { ["content"] = text.ToString().TrimEnd() };
        if (calls.Count > 0) message["tool_calls"] = calls;
        return message;
    }
}
