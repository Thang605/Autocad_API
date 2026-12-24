using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl
{
    private static string ContextSummary(JsonObject context)
    {
        var text = new StringBuilder();
        text.AppendLine("Bản vẽ: " + Path.GetFileName(context.Text("document_name")));
        text.AppendLine("Đơn vị chèn: " + context.Text("insertion_units"));
        text.AppendLine("Hệ tọa độ: " + (context.Text("coordinate_system") is { Length: > 0 } code ? code : "Chưa xác định"));
        if (context["selected"] is JsonArray selected)
        {
            text.AppendLine($"Đang chọn {context["selection_count"]} đối tượng.");
            foreach (JsonObject item in selected.OfType<JsonObject>().Take(12))
                text.AppendLine($"• {item.Text("type")}: {item.Text("name")} ({item.Text("handle")})");
        }
        if (context["warnings"] is JsonArray warnings)
            foreach (var warning in warnings.Take(5)) text.AppendLine(warning?.ToString());
        if (context["recent_operations"] is JsonArray history && history.Count > 0)
        {
            text.AppendLine("Thao tác gần nhất (xem Chi tiết để đối soát):");
            foreach (JsonObject operation in history.OfType<JsonObject>().Take(5))
                text.AppendLine(operation.Text("kind") == "profile_redraw" ?
                    $"• Trắc dọc {operation.Text("view_name")} / {operation.Text("alignment_name")} ({StatusLabel(operation.Text("status"))})" :
                    operation.Text("kind") is "alignment" or "intersection" ?
                    $"• {operation.Text("name")} ({StatusLabel(operation.Text("status"))})" :
                    $"• {operation.Text("profile_name")}: delta {operation["delta"]}, {StatusLabel(operation.Text("status"))}");
        }
        return text.ToString().TrimEnd();
    }

    private static string ResultSummary(JsonObject result)
    {
        string status = result.Text("status"), message = result.Text("message");
        if (result.Text("kind") is "alignment" or "intersection" or "profile_redraw" && message.Length > 0) return message;
        if (status == "verified")
            return $"Đã đọc lại và đối chiếu {result["verified_pvi_count"]} PVI với kế hoạch.\n" +
                (result["undo_recorded"]?.GetValue<bool>() == true ? "Bridge có ghi nhận Undo." : "Bridge không ghi nhận Undo cho thao tác này.");
        if (status == "unknown_commit") return "Chưa xác định thao tác đã ghi hay chưa. Dùng Đối soát; không chạy lại yêu cầu ghi.";
        if (status == "verification_failed") return "Đã ghi nhưng dữ liệu đọc lại khác kế hoạch. Cần kiểm tra bản vẽ và đối soát.";
        if (status == "awaiting_approval") return "Đã lập kế hoạch. Xem tab Kế hoạch để kiểm tra trước khi duyệt.";
        if (status is "error" or "refused" or "cancelled") return message.Length > 0 ? message : StatusLabel(status) + ". Xem Chi tiết.";
        if (result["pvis"] is JsonArray pvis) return $"Profile {result.Text("name")}: đã đọc {pvis.Count} PVI. Xem Chi tiết để kiểm tra số liệu.";
        if (result["matches"] is JsonArray matches) return $"Tìm thấy {matches.Count} đoạn tài liệu có nguồn và số dòng. " + message;
        return message.Length > 0 ? message : "Đã đọc dữ liệu. Trợ lý sẽ tổng hợp; số liệu gốc nằm trong tab Chi tiết.";
    }

    private static string StatusLabel(string status) => status switch
    {
        "wizard_pending" => "chờ hoàn tất trình tạo nút và đối soát",
        "verified" => "đã kiểm chứng", "verification_failed" => "kiểm chứng chưa đạt",
        "unknown_commit" or "submitted" or "unverified" => "cần đối soát",
        "refused" => "bị từ chối", "cancelled" => "đã hủy", "error" => "có lỗi", _ => status
    };

    private static string ToolLabel(string name) => name switch
    {
        "civil_plan_alignment" or "civil_plan_crossing_road" => "Tạo tim tuyến", "civil_plan_intersection" => "Tạo nút giao",
        "civil_context" => "Ngữ cảnh", "civil_inspect" => "Dữ liệu Civil 3D",
        "civil_profile" => "Trắc dọc", "civil_profile_catalog" => "Chuẩn & Nguồn trắc dọc",
        "civil_surface_check" => "Kiểm tra Surface/Corridor", "civil_property_sets" => "Property Set",
        "civil_plan_profile_shift" => "Kế hoạch dịch Profile", "civil_plan_profile_redraw" => "Kế hoạch vẽ lại trắc dọc",
        "civil_reconcile" => "Đối soát", "library_search" => "Tài liệu", _ => "Công cụ"
    };

    private void AddDetails(string label, JsonObject result)
    {
        _details.AppendText(label + "\n" + Format(result) + "\n\n");
        if (_details.TextLength > 120000) _details.Text = _details.Text[^100000..];
        _lastDetails = _details.Text;
    }
}
