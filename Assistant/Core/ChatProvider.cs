using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public interface IChatProvider
{
    Task<JsonObject> CompleteAsync(JsonArray messages, JsonArray tools, CancellationToken ct);
}

/// <summary>OpenAI-compatible Chat Completions with real function calling, no keyword fallback.</summary>
public sealed class ChatProvider(HttpClient http, AssistantSettings settings, Func<string, string?>? environment = null) : IChatProvider
{
    public async Task<JsonObject> CompleteAsync(JsonArray messages, JsonArray tools, CancellationToken ct)
    {
        settings.Validate();
        string key = environment != null ? environment(settings.ApiKeyEnvironmentVariable) ?? ""
            : ApiKeyEnvironment.Read(settings.ApiKeyEnvironmentVariable) ?? "";
        Uri endpoint = new(settings.Endpoint);
        if (!endpoint.IsLoopback && string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Chưa có API key trong biến môi trường " + settings.ApiKeyEnvironmentVariable + ".");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        var body = new JsonObject { ["model"] = settings.Model, ["messages"] = messages.DeepClone(),
            ["tools"] = tools.DeepClone(), ["tool_choice"] = "auto", ["parallel_tool_calls"] = false, ["stream"] = false };
        if (settings.ReasoningEffort is not ("" or "auto")) body["reasoning_effort"] = settings.ReasoningEffort;
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.ProviderTimeoutSeconds));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Nhà cung cấp AI trả HTTP {(int)response.StatusCode}. Kiểm tra endpoint, model và API key.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + count > 1024 * 1024) throw new InvalidOperationException("Phản hồi AI vượt giới hạn 1 MiB.");
            buffer.Write(chunk, 0, count);
        }
        var json = JsonData.Object(Encoding.UTF8.GetString(buffer.ToArray()));
        if (json["choices"] is not JsonArray choices || choices.Count == 0 ||
            choices[0]?["message"] is not JsonObject message)
            throw new InvalidOperationException("Provider không trả Chat Completions message hợp lệ.");
        if (message["tool_calls"] is JsonArray calls && calls.Count > 4)
            throw new InvalidOperationException("Provider yêu cầu quá nhiều công cụ trong một bước.");
        return message.Copy();
    }
}
