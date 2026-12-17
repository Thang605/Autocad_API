using System.Text.Json;
using MyFirstProject.Shared.Mcp;
using Audit = MyFirstProject.Shared.Mcp.McpMaterialAudit;

internal static class MaterialAuditChecks
{
    public static void Run(Action<bool, string> check)
    {
        var risk = McpBridgePolicy.ClassifyRequest("/civil", Audit.Action);
        check(risk == McpOperationRisk.Read && McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly,
            risk, "/civil:" + Audit.Action).Allowed, "Kiểm tra vật liệu: chỉ đọc");
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "S1", "S10" };
        Audit.Mapping Map(bool multiple, params Audit.MaterialItem[] items) =>
            new(new("Nhóm", "Kết cấu", multiple, items), "Đường 1", codes);
        var map = Map(false, new Audit.MaterialItem(" s10 ", "Đá"));
        check(map.Resolve("S10") == new Audit.Finding(Audit.Assigned, "corridor_shape_match", "Đá"),
            "Khớp mã Shape chính xác, giữ tên vật liệu tiếng Việt");
        check(map.Resolve("S1").Status == Audit.Missing, "Không ghép S1 với S10");
        check(Map(false, new Audit.MaterialItem("S1", "Đá"), new Audit.MaterialItem("S1", "Gạch"))
            .Resolve("S1").Reason == "multiple_materials", "Hai vật liệu cùng mã không báo đủ");
        check(Map(true, new Audit.MaterialItem("S1", "Đá")).Resolve("S1").Status == Audit.Unknown,
            "Không quy mã trần cho nhiều nguồn Corridor");
        check(Map(true, new Audit.MaterialItem("Đường 1 - S1", "Đá")).Resolve("S1").Status == Audit.Assigned,
            "Nhận đúng Corridor và mã có tiền tố");
        check(Map(false, new Audit.MaterialItem("Đường 10 - S1", "Đá")).Resolve("S1").Status == Audit.Unknown,
            "Không suy vật liệu từ Corridor khác");
        var group = new Audit.Source("G", "Kết cấu", true,
            [new("Đường 1 - S1", "Gạch"), new("Đường 10 - S1", "Đá")], CorridorNames: ["Đường 1", "Đường 10"]);
        var native = new Audit.Source("N1", "Kết cấu", false,
            [new("MoHinh BTN C12.5_0.05", "Lớp mặt"), new("MoHinh ĐÁ GRANIT_0.03", "Lát hè")]);
        var nativeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "BTN C12.5_0.05", "ĐÁ GRANIT_0.03" };
        var nativeMap = new Audit.Mapping(native, "MoHinh", nativeCodes);
        check(nativeMap.Resolve("BTN C12.5_0.05").Material == "Lớp mặt" &&
              nativeMap.Resolve("ĐÁ GRANIT_0.03").Status == Audit.Assigned,
            "Khớp tên QTOMaterialItem thực tế do Civil 3D 2027 sinh, kể cả khoảng trắng trong mã");
        var ambiguous = group with { Items = [new("Đường 1 S1", "Đá")], CorridorNames = ["Đường", "Đường 1"] };
        check(new Audit.Mapping(ambiguous, "Đường 1", codes).Resolve("S1").Status == Audit.Unknown,
            "Không ghép nhầm khi hai tên Corridor cùng là tiền tố của mục QTO");
        var firstRoad = new Audit.Mapping(group, "Đường 1", codes);
        var secondRoad = new Audit.Mapping(group, "Đường 10", codes);
        check(firstRoad.Resolve("S1").Material == "Gạch" && secondRoad.Resolve("S1").Material == "Đá",
            "Cùng nhóm cọc, hai Corridor cùng mã nhận đúng vật liệu riêng");
        check(new Audit.Mapping(group with { CorridorNames = ["Đường 1", "Đường 1 - S1"] }, "Đường 1", codes)
            .Resolve("S10").Status == Audit.Unknown, "Không suy thiếu khi nguồn không xác định");
        check(Map(false, new Audit.MaterialItem("S1", "Gạch"), new Audit.MaterialItem("?", "Đá"))
            .Resolve("S1").Status == Audit.Unknown, "Không báo đủ khi có mục chưa xác minh");
        check(Audit.Evaluate(null, null, map).Reason == "shape_without_code" &&
            Audit.Evaluate(null, "no_shapes", map).Status == Audit.Unknown, "Shape rỗng khác Subassembly không sinh Shape");
        check(Audit.Evaluate("S10", "corridor_out_of_date", map).Status == Audit.Unknown &&
            Audit.Evaluate("S10", "layout_only", map).Status == Audit.Unknown &&
            Audit.Evaluate("S10", "incomplete_geometry", map).Status == Audit.Unknown,
            "Không kết luận khi chỉ có layout hoặc thiếu dữ liệu thực tế");
        check(Audit.Evaluate("S10", null, null).Status == Audit.Unknown, "Không có nguồn lấy mẫu");
        var noList = new Audit.Mapping(new("N", "", false, []), "C", codes);
        check(noList.Resolve("S1").Reason == "no_material_list" && noList.Resolve("S1").Status == Audit.Missing,
            "Phân biệt nguồn lấy mẫu chưa có danh sách");
        var failed = new Audit.Mapping(new("N", "", false, [], false), "C", codes);
        check(failed.Resolve("S1").Status == Audit.Unknown, "Đọc lỗi không được báo thiếu");
        Audit.Row row = new("A", "1", "Vỉa hè", "2", "Left", "S10", "Đá", Audit.Assigned,
            "corridor_shape_match", "Đường 1", "Nhóm", "Kết cấu", "applied", new("C", "S", null, "shape_style"));
        var missing = row with { shape_code = "S1", material = null, status = Audit.Missing, reason = "not_in_material_list" };
        JsonElement Report(Audit.Row[] rows, int page = 1, bool summary = false, params string[] warnings) =>
            JsonSerializer.SerializeToElement(Audit.Report("Test.dwg", "", rows, warnings, summary, page, 1, 50));
        var first = Report([row, missing]);
        var second = Report([row, missing], 2);
        check(first.GetProperty("has_more").GetBoolean() && !second.GetProperty("has_more").GetBoolean() &&
            second.GetProperty("rows")[0].GetProperty("status").GetString() == Audit.Missing &&
            second.GetProperty("summary").GetProperty("missing").GetInt32() == 1,
            "Phân trang không làm mất thống kê toàn bộ, style không thay thế vật liệu");
        check(Report([row], int.MaxValue).GetProperty("returned").GetInt32() == 0 &&
            Report([row], summary: true).GetProperty("rows").GetArrayLength() == 0,
            "Trang vượt giới hạn và chế độ tóm tắt");
        check(Report([row]).GetProperty("summary").GetProperty("all_assigned").GetBoolean() &&
            !Report([]).GetProperty("summary").GetProperty("all_assigned").GetBoolean() &&
            !Report([row], 1, false, "read_error").GetProperty("summary").GetProperty("all_assigned").GetBoolean(),
            "Không báo đủ khi kết quả trống hoặc chỉ đọc được một phần");
    }
}
