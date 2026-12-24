using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public sealed partial class ProfilePlans
{
    private static bool IsRedraw(JsonObject plan) => plan.Text("kind") == "profile_redraw";

    public async Task<JsonObject> PrepareRedrawAsync(string documentId, JsonObject args, CancellationToken ct)
    {
        var input = args.Copy();
        input["document_id"] = documentId;
        input["expected_document_id"] = documentId;
        var plan = (await bridge.RequestAsync("/assistant/profile-redraw-preview", input, ct)).RequireSuccess();
        if (plan.Text("status") != "ok" || plan.Text("kind") != "profile_redraw" ||
            plan.Text("document_id") != documentId || plan["preview_rows"] is not JsonArray rows || rows.Count == 0)
            throw new InvalidOperationException("Bridge chưa trả bản xem trước vẽ lại trắc dọc cho đúng bản vẽ.");
        _ = plan.Number("revision");
        plan["status"] = "awaiting_approval";
        plan["session"] = bridge.Session!.PublicInfo();
        plan["plan_id"] = Guid.NewGuid().ToString("N");
        plan["expires_utc"] = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O");
        if (_plans.Count >= 30) _plans.Clear();
        _plans.Add(plan.Text("plan_id"), plan);
        return plan.Copy();
    }

    private static JsonObject RedrawPayload(JsonObject plan)
    {
        var payload = plan.Copy();
        payload.Remove("status");
        payload.Remove("session");
        payload.Remove("plan_id");
        payload.Remove("expires_utc");
        payload.Remove("preview_rows");
        payload["document_id"] = plan.Text("document_id");
        payload["expected_document_id"] = plan.Text("document_id");
        payload["expected_revision"] = plan.Number("revision");
        payload["operation_id"] = plan.Text("operation_id");
        return payload;
    }

    private async Task<JsonObject> VerifyRedrawAsync(JsonObject plan, JsonObject result, CancellationToken ct)
    {
        plan["status"] = "unverified";
        Save(plan);
        var query = new JsonObject
        {
            ["document_id"] = plan.Text("document_id"),
            ["expected_document_id"] = plan.Text("document_id"),
            ["alignment_handle"] = plan.Text("alignment_handle"),
            ["view_handle"] = result.Text("view_handle"),
            ["eg_handle"] = result.Text("eg_handle"),
            ["fg_handle"] = result.Text("fg_handle"),
            ["replace_view_handle"] = plan.Text("replace_view_handle")
        };
        var after = (await bridge.RequestAsync("/assistant/profile-redraw-read", query, ct)).RequireSuccess();
        bool matched = ProfileRedrawRules.VerifyReadback(plan, result, after);
        plan["status"] = matched ? "verified" : "verification_failed";
        Save(plan);
        return new JsonObject
        {
            ["status"] = plan.Text("status"),
            ["kind"] = "profile_redraw",
            ["operation_id"] = plan.Text("operation_id"),
            ["result"] = result.Copy(),
            ["after"] = after,
            ["undo_recorded"] = result["undo_recorded"]?.DeepClone() ?? JsonValue.Create(false),
            ["message"] = matched
                ? $"Đã vẽ lại và hậu kiểm trắc dọc '{plan.Text("view_name")}' (khung, bộ bảng Band Set, đường tự nhiên EG và PVI đường đỏ)."
                : "Đã ghi trắc dọc nhưng dữ liệu đọc lại khác kế hoạch. Cần kiểm tra bản vẽ; không tự chạy lại."
        };
    }
}
