using System.Text.Json.Nodes;

internal static class Checks
{
    public static int Passed;
    public static void That(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + label);
        Console.WriteLine("PASS: " + label); Passed++;
    }
    public static async Task Throws(Func<Task> action, string label)
    {
        bool failed = false;
        try { await action(); } catch (Exception) { failed = true; }
        That(failed, label);
    }
    public static JsonObject Args(string json) => System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
}
