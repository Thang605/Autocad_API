using System.Text.Json;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public static class JsonData
{
    public static JsonObject Object(string json) => JsonNode.Parse(json) as JsonObject
        ?? throw new InvalidOperationException("Phản hồi phải là JSON object.");
    public static string Text(this JsonObject obj, string key) => obj[key]?.GetValue<string>() ?? "";
    public static long Number(this JsonObject obj, string key)
    {
        if (obj[key] is JsonValue value)
        {
            if (value.TryGetValue<long>(out long result)) return result;
            if (value.TryGetValue<int>(out int integer)) return integer;
        }
        throw new InvalidOperationException("Thiếu trường số nguyên: " + key);
    }
    public static JsonObject Copy(this JsonObject obj) => (JsonObject)obj.DeepClone();
    public static JsonObject Error(string code, string message) => new()
        { ["status"] = "error", ["error_code"] = code, ["message"] = message };
    public static JsonObject RequireSuccess(this JsonObject obj)
    {
        if (obj.Text("status") is "error" or "unknown_commit")
            throw new InvalidOperationException(obj.Text("error_code") + ": " + obj.Text("message"));
        return obj;
    }
}
