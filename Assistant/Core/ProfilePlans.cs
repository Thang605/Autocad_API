using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public sealed partial class ProfilePlans(IBridgeClient bridge, string? journalFolder = null)
{
    private readonly Dictionary<string, JsonObject> _plans = [];
    public void DiscardPreviews() => _plans.Clear();
    private readonly string _folder = journalFolder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Civil3D_Tools_AI", "operations");

    public async Task<JsonObject> PrepareAsync(string documentId, string handle, double delta,
        double? start, double? end, CancellationToken ct)
    {
        if (!double.IsFinite(delta) || Math.Abs(delta) < 0.00001 ||
            start.HasValue && !double.IsFinite(start.Value) || end.HasValue && !double.IsFinite(end.Value) ||
            start.HasValue && end.HasValue && start > end)
            throw new ArgumentException("Delta phải hữu hạn, khác 0; khoảng lý trình phải hợp lệ.");
        if (_plans.Count >= 30) _plans.Clear();
        var before = await ReadAsync(documentId, handle, ct);
        before.RequireSuccess();
        if (before.Text("profile_type") != "FG" || before["is_reference"]?.GetValue<bool>() == true)
            throw new InvalidOperationException("Chỉ dịch Profile thiết kế FG; không sửa Profile lấy từ Surface.");
        var changes = new JsonArray();
        foreach (JsonObject pvi in ((JsonArray)before["pvis"]!).Select(n => n!.AsObject()))
        {
            double station = pvi["station"]!.GetValue<double>();
            double elevation = pvi["elevation"]!.GetValue<double>();
            if ((!start.HasValue || station >= start) && (!end.HasValue || station <= end))
            {
                if (!double.IsFinite(elevation + delta)) throw new ArgumentException("Cao độ vượt miền hữu hạn.");
                changes.Add(new JsonObject { ["index"] = pvi["index"]!.DeepClone(), ["station"] = station,
                    ["before"] = elevation, ["after"] = elevation + delta });
            }
        }
        if (changes.Count == 0) throw new InvalidOperationException("Không có PVI trong khoảng đã chọn.");
        var plan = new JsonObject
        {
            ["status"] = "awaiting_approval", ["plan_id"] = Guid.NewGuid().ToString("N"),
            ["expires_utc"] = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O"),
            ["session"] = bridge.Session!.PublicInfo(), ["document_id"] = documentId,
            ["revision"] = before["revision"]!.DeepClone(), ["handle"] = handle,
            ["profile_name"] = before["name"]!.DeepClone(), ["delta"] = delta,
            ["start"] = start, ["end"] = end, ["changes"] = changes,
            ["before_snapshot"] = before,
            ["effect"] = "Dịch cao độ PVI. Không tự Rebuild Corridor; kiểm tra các đối tượng phụ thuộc sau thay đổi."
        };
        _plans.Add(plan.Text("plan_id"), plan);
        var preview = plan.Copy();
        preview.Remove("before_snapshot");
        return preview;
    }

    public async Task<JsonObject> ApplyAsync(string id, bool approved, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!approved) throw new InvalidOperationException("Cần người dùng duyệt đúng kế hoạch trước khi ghi.");
        if (!_plans.Remove(id, out var plan)) throw new InvalidOperationException("Kế hoạch không tồn tại hoặc đã dùng.");
        if (DateTimeOffset.Parse(plan.Text("expires_utc")) < DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Kế hoạch hết hạn; đọc lại và lập kế hoạch mới.");
        AssertSession(plan);
        if (Pending().Count > 0) throw new InvalidOperationException("Còn thao tác chưa đối soát. Dùng civil_reconcile trước khi ghi.");
        string op = Guid.NewGuid().ToString("N");
        plan["operation_id"] = op;
        plan["submitted_utc"] = DateTimeOffset.UtcNow.ToString("O");
        plan["status"] = "submitted";
        Save(plan); // Durable before dispatch: a crashed UI cannot unknowingly repeat a write.
        bool road = IsRoad(plan), redraw = IsRedraw(plan);
        var payload = road ? RoadPayload(plan) : redraw ? RedrawPayload(plan) : new JsonObject
        {
            ["document_id"] = plan["document_id"]!.DeepClone(),
            ["expected_document_id"] = plan["document_id"]!.DeepClone(),
            ["expected_revision"] = plan["revision"]!.DeepClone(),
            ["operation_id"] = op, ["handle"] = plan["handle"]!.DeepClone(),
            ["delta"] = plan["delta"]!.DeepClone(), ["start"] = plan["start"]?.DeepClone(), ["end"] = plan["end"]?.DeepClone()
        };
        try
        {
            string route = road ? "/assistant/road-apply" : redraw ? "/assistant/profile-redraw-apply" : "/assistant/profile-shift";
            var result = await bridge.RequestAsync(route, payload, ct);
            if (result.Text("status") == "error" && result["nothing_ran"]?.GetValue<bool>() == true)
            {
                plan["status"] = "refused"; Save(plan); return result;
            }
            if (result.Text("status") is "success" or "ok") return await VerifyAsync(plan, result, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException) { }
        // Never retry a mutation. Cancellation also needs reconciliation with a fresh token.
        using var reconcile = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        return await ReconcileAsync(op, reconcile.Token);
    }

    public JsonArray Pending()
    {
        var pending = new JsonArray();
        if (!Directory.Exists(_folder)) return pending;
        foreach (string file in Directory.EnumerateFiles(_folder, "*.json"))
        {
            var record = JsonData.Object(File.ReadAllText(file));
            if (record.Text("status") is "submitted" or "unverified" or "unknown_commit" or "verification_failed")
                pending.Add(new JsonObject { ["operation_id"] = record.Text("operation_id"),
                    ["document_id"] = record.Text("document_id"), ["status"] = record.Text("status") });
        }
        return pending;
    }

    public JsonArray Recent(string? documentId = null)
    {
        var recent = new JsonArray();
        if (!Directory.Exists(_folder)) return recent;
        foreach (string file in Directory.EnumerateFiles(_folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).Take(10))
        {
            var record = JsonData.Object(File.ReadAllText(file));
            if (documentId != null && (record.Text("document_id") != documentId || bridge.Session == null ||
                !JsonNode.DeepEquals(record["session"], bridge.Session.PublicInfo()))) continue;
            var item = new JsonObject();
            foreach (string field in new[] { "operation_id", "status", "submitted_utc", "document_id", "profile_name", "view_name", "alignment_name", "handle", "delta", "start", "end", "kind", "name" })
                item[field] = record[field]?.DeepClone();
            recent.Add(item);
        }
        return recent;
    }

    public async Task<JsonObject> ReconcileAsync(string operationId, CancellationToken ct, string? documentId = null)
    {
        if (!Guid.TryParseExact(operationId, "N", out _)) throw new ArgumentException("Mã thao tác không hợp lệ.");
        var plan = JsonData.Object(File.ReadAllText(Path.Combine(_folder, operationId + ".json")));
        if (documentId != null && plan.Text("document_id") != documentId)
            throw new InvalidOperationException("Không thể đối soát thao tác thuộc bản vẽ khác.");
        AssertSession(plan);
        try
        {
            if (plan.Text("kind") == "intersection" && plan["dispatch_result"] is JsonObject dispatch)
                return await VerifyRoadAsync(plan, dispatch, ct, reconcile: true);
            var journal = await bridge.OperationAsync(operationId, ct);
            if (journal.Text("operation_status") == "Committed" && journal["result"] is JsonObject result)
                return IsRoad(plan) ? await VerifyRoadAsync(plan, result, ct, reconcile: true) : await VerifyAsync(plan, result, ct);
            if (journal.Text("operation_status") is "Refused" or "Cancelled")
            {
                plan["status"] = "refused"; Save(plan);
                return new JsonObject { ["status"] = "refused", ["operation_id"] = operationId, ["journal"] = journal };
            }
            plan["status"] = "unknown_commit"; Save(plan);
            return new JsonObject { ["status"] = "unknown_commit", ["operation_id"] = operationId,
                ["journal"] = journal, ["message"] = "Chưa xác định kết quả. Không gửi lại thao tác ghi; tiếp tục đối soát hoặc kiểm tra bản vẽ." };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException)
        {
            plan["status"] = "unknown_commit"; Save(plan);
            return new JsonObject { ["status"] = "unknown_commit", ["operation_id"] = operationId,
                ["message"] = "Mất kết nối khi đối soát. Chưa thể khẳng định thao tác thành công; không tự chạy lại." };
        }
    }

    private async Task<JsonObject> VerifyAsync(JsonObject plan, JsonObject result, CancellationToken ct)
    {
        if (IsRoad(plan)) return await VerifyRoadAsync(plan, result, ct);
        if (IsRedraw(plan)) return await VerifyRedrawAsync(plan, result, ct);
        plan["status"] = "unverified"; Save(plan);
        var after = (await ReadAsync(plan.Text("document_id"), plan.Text("handle"), ct)).RequireSuccess();
        var before = (JsonObject)plan["before_snapshot"]!;
        var expected = ((JsonArray)before["pvis"]!).DeepClone().AsArray();
        foreach (JsonObject change in ((JsonArray)plan["changes"]!).Select(n => n!.AsObject()))
            expected[(int)change.Number("index")]!["elevation"] = change["after"]!.DeepClone();
        bool matches = after.Text("handle").Equals(plan.Text("handle"), StringComparison.OrdinalIgnoreCase) &&
            after.Text("document_id") == plan.Text("document_id") && MatchPvis(expected, (JsonArray)after["pvis"]!);
        // Completed writes are never retried, even when independent verification disagrees.
        plan["status"] = matches ? "verified" : "verification_failed"; Save(plan);
        return new JsonObject
        {
            ["status"] = plan.Text("status"), ["operation_id"] = plan.Text("operation_id"),
            ["verified_pvi_count"] = matches ? expected.Count : 0, ["result"] = result.Copy(),
            ["after"] = after, ["undo_recorded"] = result["undo_recorded"]?.DeepClone() ?? JsonValue.Create(false),
            ["message"] = matches ? "Đã đọc lại và đối chiếu toàn bộ PVI." : "Đã ghi nhưng kết quả đọc lại khác kế hoạch. Cần kiểm tra bản vẽ; không tự chạy lại."
        };
    }

    public static bool MatchPvis(JsonArray expected, JsonArray actual)
    {
        if (expected.Count != actual.Count) return false;
        for (int i = 0; i < expected.Count; i++)
            foreach (string field in new[] { "station", "elevation" })
            {
                double x = expected[i]![field]!.GetValue<double>(), y = actual[i]![field]!.GetValue<double>();
                if (!double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x - y) > 0.000001) return false;
            }
        return true;
    }

    private Task<JsonObject> ReadAsync(string document, string handle, CancellationToken ct) =>
        bridge.RequestAsync("/assistant/profile", new JsonObject
            { ["document_id"] = document, ["expected_document_id"] = document, ["handle"] = handle }, ct);

    private void AssertSession(JsonObject plan)
    {
        if (bridge.Session == null || !JsonNode.DeepEquals(plan["session"], bridge.Session.PublicInfo()))
            throw new InvalidOperationException("Phiên Civil 3D đã thay đổi. Không thể dùng kế hoạch/journal của phiên cũ.");
    }

    private void Save(JsonObject plan)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, plan.Text("operation_id") + ".json");
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, plan.ToJsonString());
        File.Move(temporary, path, overwrite: true);
    }
}
