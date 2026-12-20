namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class ProfileChecks
{
    internal static void Run()
    {
        GradePoint[] p = [new(10, 5, 0), new(110, 10, 40), new(210, 5, 0)];
        var view = ProfileViewSpec.Example() with { X = 0, Y = 0, CheckStations = [103, 110] };
        void Check(ProfileViewSpec v, GradePoint[] points) => ProfileAudit.Validate(v, "Đỏ", points, 0, 210);
        Check(view, p);
        Check(view, [p[0], p[2]]);
        Reject(() => Check(view with { X = null }, p), "X");
        Reject(() => Check(view with { GroundName = "đỏ" }, p), "trùng");
        Reject(() => Check(view with { BandSet = " " }, p), "BandSet");
        Reject(() => Check(view with { ElevationTolerance = 0 }, p), "dung sai");
        Reject(() => Check(view with { GradeTolerancePercent = double.NaN }, p), "dung sai");
        Reject(() => Check(view with { DataBands = ["EG/XX"] }, p), "DataBands");
        Reject(() => Check(view with { CheckStations = [9] }, p), "9");
        Reject(() => Check(view, [p[0], p[2] with { Station = 210.00001 }]), "tim");
        Reject(() => Check(view, [p[0] with { Length = 2 }, p[1], p[2]]), "đầu");
        Reject(() => Check(view, [p[0], p[1], p[1], p[2]]), "tăng");
        Reject(() => Check(view, [p[0], p[1], new(130, 9, 20), p[2]]), "chồng");
        Reject(() => Check(view, [p[0], p[1] with { Z = double.NaN }, p[2]]), "110");

        var stations = ProfileAudit.Stations(p, view.CheckStations);
        if (!stations.SequenceEqual(new double[] { 10, 50, 90, 100, 103, 110, 120, 130, 170, 210 }))
            throw new InvalidOperationException("Thiếu mốc tiếp tuyến, cong đứng hoặc điểm kiểm tra.");
        // Hai dốc +5% và -5%, L = 40 m: Z trên cong ở lý trình PVI thấp hơn đỉnh 0,5 m.
        ProfileAudit.CheckElevation(p, 110, 9.5, 0.001);
        Reject(() => ProfileAudit.CheckElevation(p, 110, 10, 0.001), "110");
        Reject(() => ProfileAudit.CheckElevation(p, 110, double.NaN, 0.001), "110");
        var control = new Control(110, 9.5, 9.7, "Cống thử");
        ProfileAudit.CheckControl(p, control, 9.5, 0.002);
        // Trong dung sai hình học nhưng dưới giới hạn khống chế vẫn phải dừng.
        Reject(() => ProfileAudit.CheckControl(p, control, 9.499, 0.002), "Cống thử");
        Reject(() => ProfileAudit.CheckControl(p, control, 10, 0.002), "110");
        ProfileAudit.CheckGrade(p[0], p[1], 0.05001, 0.002);
        Reject(() => ProfileAudit.CheckGrade(p[0], p[1], 0.0501, 0.002), "dốc");
    }

    private static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (InvalidOperationException e) when (e.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new InvalidOperationException($"Không chặn lỗi trắc dọc: {reason}.");
    }
}
