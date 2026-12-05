using Civil3D.Assistant;
using System.Text.Json.Nodes;

internal sealed class FakeBridge : IBridgeClient
{
    public BridgeSession? Session { get; set; } = new() { Pid = 123, Port = 20000, BuildId = "test", StartedUtc = "start" };
    public int Writes, Reconciles;
    public bool ThrowAfterCommit, Unknown, TamperReadback;
    public long Revision = 4;
    public JsonObject Profile = Checks.Args("{\"status\":\"ok\",\"document_id\":\"doc-A\",\"handle\":\"AB\",\"name\":\"Thiết kế\",\"profile_type\":\"FG\",\"revision\":4,\"pvis\":[{\"index\":0,\"station\":0,\"elevation\":10},{\"index\":1,\"station\":100,\"elevation\":20},{\"index\":2,\"station\":200,\"elevation\":15}]}");
    public JsonObject Result = new() { ["status"] = "success", ["undo_recorded"] = true };

    public Task<JsonObject> ConnectAsync(int? pid, CancellationToken ct) => Task.FromResult(new JsonObject { ["status"] = "ok" });
    public Task<JsonObject> RequestAsync(string route, JsonObject args, CancellationToken ct)
    {
        Checks.That(args.Text("expected_document_id") == "doc-A", "request remains bound to document A");
        if (route == "/assistant/profile")
        {
            var snapshot = Profile.Copy(); snapshot["revision"] = Revision;
            if (TamperReadback && Writes > 0) snapshot["pvis"]![2]!["elevation"] = 999.0;
            return Task.FromResult(snapshot);
        }
        if (route == "/assistant/profile-shift")
        {
            Writes++;
            if (args.Number("expected_revision") != Revision)
                return Task.FromResult(new JsonObject { ["status"] = "error", ["error_code"] = "stale_revision", ["nothing_ran"] = true });
            double delta = args["delta"]!.GetValue<double>();
            foreach (var pvi in Profile["pvis"]!.AsArray())
            {
                double station = pvi!["station"]!.GetValue<double>();
                if ((args["start"] == null || station >= args["start"]!.GetValue<double>()) &&
                    (args["end"] == null || station <= args["end"]!.GetValue<double>()))
                    pvi["elevation"] = pvi["elevation"]!.GetValue<double>() + delta;
            }
            Revision++;
            if (ThrowAfterCommit) throw new HttpRequestException("Lost response after commit");
            return Task.FromResult(Result.Copy());
        }
        return Task.FromResult(new JsonObject { ["status"] = "ok", ["document_id"] = "doc-A" });
    }
    public Task<JsonObject> OperationAsync(string id, CancellationToken ct)
    {
        Reconciles++;
        return Task.FromResult(new JsonObject { ["status"] = "ok",
            ["operation_status"] = Unknown ? "Running" : "Committed", ["result"] = Result.Copy() });
    }
}
