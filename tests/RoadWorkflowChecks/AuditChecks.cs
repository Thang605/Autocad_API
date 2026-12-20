using MyFirstProject.Shared.Geometry;
internal static class AuditChecks
{
    public static void Run()
    {
        static void Require(bool condition, string key)
        {
            if (!condition) throw new Exception(key);
        }
        Require(!RoadAudit.Below(249.9999999997, 250, 1e-6), "sai số R");
        Require(RoadAudit.Below(249.99, 250, 1e-6), "R thiếu thật");
        var points = Enumerable.Range(0, 22).Select(i => new AxisSample(i, i / 10.0, i is not (>= 10 and <= 12 or 20))).ToArray();
        var results = RoadAudit.Evaluate(points, 1e-6);
        var gaps = results.Where(r => r.Kind == "Ngoài TIN").ToArray();
        Require(gaps.Length == 2 && gaps[0].Station == 10 && gaps[0].End == 12 && gaps[0].Count == 3 &&
            gaps[1].Station == 20 && gaps[1].Count == 1, "phân nhóm TIN");
        Require(results.Single(r => r.Kind == "Lệch tim").Station == 21, "lệch lớn nhất");
        var stations = RoadAudit.Stations(5.1, 7.25, 1, new[] { 5.1, 6.8, 7.25 });
        Require(stations.SequenceEqual(new[] { 5.1, 6.1, 6.8, 7.1, 7.25 }), "cuối lẻ, điểm nối");
        foreach (var step in new[] { 0d, -1, double.NaN, double.PositiveInfinity, 1e-12 })
        {
            try { RoadAudit.Stations(0, 100, step, []); throw new Exception("bước không hợp lệ"); }
            catch (ArgumentException) { }
        }
        var missing = RoadAudit.Evaluate([new AxisSample(1, null, null)], 1e-6);
        Require(missing.All(r => r.Level == "Thiếu dữ liệu") && missing.Length == 2, "không có nguồn");
        Require(RoadAudit.JoinError(0, Math.Tau - 1e-9) == false, "hướng qua không");
        Require(RoadAudit.JoinError(.002, 0) && RoadAudit.JoinError(0, .01), "gián đoạn");
        Require(RoadAudit.Gap(1, true, 0, false, 60, 25)?.Level == "Cảnh báo", "chêm 0 giữa hai cong ngược chiều");
        Require(!RoadAudit.StartsGap(false, 3, 3) && RoadAudit.StartsGap(false, 3, 4) &&
            !RoadAudit.StartsGap(true, 2, 3), "không tính mối nối bên trong SCS");
        Require(RoadAudit.SegmentDistance(new(3, 5), new(0,0), new(10,0)) == 5 &&
            RoadAudit.SegmentDistance(new(-3, 4), new(0,0), new(10,0)) == 5 &&
            RoadAudit.SegmentDistance(new(13, 4), new(0,0), new(10,0)) == 5, "chiếu giới hạn hai đầu");
        Require(RoadAudit.Gap(1, true, 42, true, 60, 25)?.Level == "Cảnh báo", "chêm cùng chiều");
        Require(RoadAudit.Gap(1, true, 42, false, 60, 25)?.Level == "Đạt", "chêm ngược chiều");
    }
}
