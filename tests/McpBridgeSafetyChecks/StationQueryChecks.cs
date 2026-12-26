using System.Text.Json;
using Query = MyFirstProject.Shared.Mcp.McpStationQuery;

internal static class StationQueryChecks
{
    public static void Run(Action<bool, string> check)
    {
        int surfaces = 0, profiles = 0;
        double Sample(double x, double y) { surfaces++; return x + y; }
        double Profile(double s) { profiles++; return s; }
        (double, double) Locate(double s, double o) => s switch
        {
            125 => throw new ArgumentOutOfRangeException(),
            126 => (double.NaN, 0),
            _ => (s, o)
        };
        using var doc = JsonDocument.Parse("""
            {"stations":[125,126,{},null,{"station":1,"offset":"x"},0,{"station":4.1236,"offset":-3}]}
            """);
        var rows = Query.Read(doc.RootElement, Locate, null, Sample, Profile);
        check(rows.Count == 7 && rows.Take(5).All(r => r.x == null && r.y == null && r.surface_elevation == null
            && r.profile_elevation == null && r.error_code != null), "Không thay lý trình lỗi bằng tọa độ gốc");
        check(surfaces == 2 && profiles == 2 && rows[0].error_code == "point_location_failed",
            "Không tra mặt hoặc trắc dọc sau lỗi PointLocation");
        check(rows[5].x == 0 && rows[5].y == 0 && rows[5].surface_elevation == 0 && rows[5].error_code == null,
            "Tọa độ gốc hợp lệ vẫn được tra");
        check(rows[6].index == 6 && rows[6].offset == -3 && rows[6].x == 4.124 && rows[6].surface_elevation == 1.124,
            "Dòng sau lỗi vẫn giữ chỉ số, độ lệch có dấu và làm tròn sau khi tra");
        using var xy = JsonDocument.Parse("""{"points":[[1,2],[3,"sai",4],[7,8],[1e499,9]],"stations":[5]}""");
        rows = Query.Read(xy.RootElement, null, (x,y) => x == 7 ? throw new ArgumentException() : (x,y), Sample, Profile);
        check(rows.Count == 5 && rows[0].station == 1 && rows[0].profile_elevation == 1 && rows[0].surface_elevation == 3,
            "Tra XY và lý trình chung danh sách");
        check(rows[1].error_code == "invalid_point" && rows[3].error_code == "invalid_point" && rows[4].error_code == "alignment_required",
            "Không dồn cột sai, không bỏ lý trình thiếu tuyến");
        check(rows[2].error_code == "station_offset_failed" && rows[2].surface_elevation == 15 && rows[2].station == null,
            "XY hợp lệ giữ được cao độ mặt dù không chiếu được lên tuyến");
        rows = Query.Read(doc.RootElement, Locate, null, (_,_) => throw new ArgumentException(), _ => double.PositiveInfinity);
        check(rows[5].error_code != null && rows[5].surface_elevation == null && rows[5].profile_elevation == null,
            "Lỗi cao độ không làm hỏng JSON toàn lô");
        CheckGuards(check);
        check(!Query.MatchesDrawing("C:/A/T.dwg", @"D:\B\T.dwg") && Query.MatchesDrawing("D:/B/T.dwg", @"d:\B\T.dwg"),
            "Trùng tên DWG khác thư mục không khớp đường dẫn");
        check(Query.SourceError(doc.RootElement, "", "EG", "", false) == "alignment_required" &&
              Query.SourceError(doc.RootElement, "T", "", "", false) == "source_required" &&
              Query.SourceError(doc.RootElement, "T", "", "", true) == null,
            "Không chọn tuyến đầu, không trả cao độ khi không chỉ nguồn");
        using var pointOnly = JsonDocument.Parse("""{"points":[[0,0]]}""");
        check(Query.SourceError(pointOnly.RootElement, "", "EG", "", false) == null &&
              Query.SourceError(pointOnly.RootElement, "", "", "FG", false) == "alignment_required",
            "XY chỉ cần mặt, trắc dọc luôn cần tuyến chính xác");
        check(Query.Validate(doc.RootElement, "Feet", "Feet", null, true) == "units_mismatch" &&
              Query.Validate(doc.RootElement, "Feet", "Feet", null) == null,
            "Đổi mặc định mét, tra cũ không áp đặt đơn vị hay CRS khi không yêu cầu");
    }

    private static void CheckGuards(Action<bool, string> check)
    {
        check(MyFirstProject.Shared.Mcp.McpBridgePolicy.ClassifyRequest("/civil", "station_offset_convert") ==
            MyFirstProject.Shared.Mcp.McpOperationRisk.Read, "Chuyển đổi tuyến chỉ đọc");
        using var input = JsonDocument.Parse("""
            {"expected_units":"meters","expected_coordinate_system":" TEST-01 ","points":[[1.123456,2]],"stations":[10]}
            """);
        string? Validate(string civil, string cad, string crs) => Query.Validate(input.RootElement, civil, cad, crs);
        check(Validate("Meters", "Meters", "test-01") == null, "Khớp cả đơn vị Civil, CAD và mã hệ");
        check(Validate("Feet", "Meters", "TEST-01") == "units_mismatch" &&
            Validate("Meters", "Undefined", "TEST-01") == "units_mismatch", "Từ chối lệch hoặc thiếu đơn vị");
        check(Validate("Meters", "Meters", "TEST-010") == "coordinate_system_mismatch" &&
            Validate("Meters", "Meters", "") == "coordinate_system_missing", "Không ghép một phần hoặc mặc định CRS");
        var rows = Query.Read(input.RootElement, (s,o) => (s,o), (x,y) => (x,y), null, null, round:false);
        check(rows[0].station == 1.123456 && rows[1].x == 10, "Chuyển đổi hai chiều không làm tròn trung gian");
        string? Error(object obj) => Query.Validate(JsonSerializer.SerializeToElement(obj), "Meters", "Meters", "ABC");
        check(Error(new { stations = new[] { 1 }, expected_units = 6 }) == "invalid_expected_units" &&
            Error(new { stations = new[] { 2 }, expected_coordinate_system = " " }) == "invalid_expected_coordinate_system",
            "Không bỏ qua điều kiện rỗng hoặc sai kiểu");
        check(Error(new { points = true }) == "invalid_batch" && Error(new { stations = Array.Empty<int>() }) == "empty_batch" &&
            Error(new { stations = new int[1000], points = new[] { new[] { 1,2 } } }) == "batch_too_large",
            "Kiểm tra danh sách trước khi truy vấn");
    }
}
