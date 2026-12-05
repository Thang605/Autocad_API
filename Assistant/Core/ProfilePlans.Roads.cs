using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public sealed partial class ProfilePlans
{
    private static bool IsRoad(JsonObject plan) => plan.Text("kind") is "alignment" or "intersection";

    internal async Task<JsonObject> PrepareRoadAsync(string document, string tool, JsonObject args, CancellationToken ct)
    {
        var input = args.Copy();
        string kind = tool == "civil_plan_intersection" ? "intersection" : "alignment";
        input["kind"] = kind;
        input["document_id"] = document;
        input["expected_document_id"] = document;
        var plan = (await bridge.RequestAsync("/assistant/road-preview", input, ct)).RequireSuccess();
        if (plan.Text("status") == "choose_location") return plan;
        if (plan.Text("status") != "ok" || plan.Text("kind") != kind || plan.Text("document_id") != document ||
            plan["points"] is not JsonArray points || points.Count < (kind == "alignment" ? 2 : 1))
            throw new InvalidOperationException("Cầu nối chưa trả bản xem trước hình học cho đúng bản vẽ.");
        _ = plan.Number("revision");
        plan["status"] = "awaiting_approval";
        plan["session"] = bridge.Session!.PublicInfo();
        plan["plan_id"] = Guid.NewGuid().ToString("N");
        plan["expires_utc"] = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O");
        if (_plans.Count >= 30) _plans.Clear();
        _plans.Add(plan.Text("plan_id"), plan);
        return plan.Copy();
    }

    private static JsonObject RoadPayload(JsonObject plan)
    {
        var request = new JsonObject { ["kind"] = plan.Text("kind"), ["name"] = plan.Text("name"),
            ["document_id"] = plan.Text("document_id"), ["expected_document_id"] = plan.Text("document_id"),
            ["expected_revision"] = plan.Number("revision"), ["operation_id"] = plan.Text("operation_id") };
        if (plan.Text("kind") == "alignment") request["points"] = plan["points"]!.DeepClone();
        else
        {
            request["primary"] = plan.Text("primary");
            request["secondary"] = plan.Text("secondary");
            request["location"] = plan["points"]![0]!.DeepClone();
        }
        return request;
    }

    private async Task<JsonObject> VerifyRoadAsync(JsonObject plan, JsonObject result, CancellationToken ct, bool reconcile = false)
    {
        bool wizard = plan.Text("kind") == "intersection";
        if (wizard && result["wizard_queued"]?.GetValue<bool>() != true)
            throw new InvalidOperationException("Chưa xác nhận Civil 3D đã nhận lệnh mở trình tạo nút.");
        var request = RoadPayload(plan);
        request.Remove("expected_revision");
        request.Remove("operation_id");
        if (!wizard) request["handle"] = result.Text("handle");
        bool matched = false;
        JsonObject? snapshot = null;
        if (!wizard || reconcile)
        {
            snapshot = (await bridge.RequestAsync("/assistant/road-read", request, ct)).RequireSuccess();
            if (snapshot.Text("document_id") != plan.Text("document_id"))
                throw new InvalidOperationException("Bản vẽ đọc lại không khớp kế hoạch.");
            matched = wizard ? snapshot["found"]?.GetValue<bool>() == true :
                snapshot.Text("name") == plan.Text("name") && snapshot.Text("handle") == result.Text("handle") &&
                MatchSegments(plan["points"]!.AsArray(), snapshot);
        }
        plan["status"] = matched ? "verified" : wizard ? "wizard_pending" : "verification_failed";
        if (wizard) plan["dispatch_result"] = result.Copy();
        Save(plan);
        return new JsonObject { ["status"] = plan.Text("status"), ["kind"] = plan.Text("kind"),
            ["operation_id"] = plan.Text("operation_id"), ["after"] = snapshot, ["result"] = result.Copy(),
            ["message"] = matched ? (wizard ? "Đã tìm thấy Intersection của đúng hai tim tuyến tại giao điểm đã duyệt." :
                "Đã tạo tim tuyến và đối chiếu đầu, cuối từng đoạn thẳng với các điểm đã duyệt.") :
                wizard ? $"Hoàn tất Create Intersection tại WCS {plan["points"]![0]} với đường chính đã chọn, rồi bấm Đối soát. Chưa xác nhận có đối tượng nút giao." :
                "Đã ghi tuyến nhưng hình học đọc lại khác kế hoạch." };
    }

    private static bool MatchSegments(JsonArray points, JsonObject actual)
    {
        if (actual["segments"] is not JsonArray segments || segments.Count != points.Count - 1 ||
            actual.Number("entity_count") != segments.Count) return false;
        for (int i = 0; i < segments.Count; i++)
            for (int j = 0; j < 4; j++)
            {
                double want = points[i + j / 2]![j % 2]!.GetValue<double>();
                if (segments[i] is not JsonArray seg || seg.Count != 4 ||
                    !(Math.Abs(want - seg[j]!.GetValue<double>()) <= 1e-6)) return false;
            }
        return true;
    }
}
