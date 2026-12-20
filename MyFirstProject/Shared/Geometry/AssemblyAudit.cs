namespace MyFirstProject.Shared.Geometry;

public static partial class AssemblyAudit
{
    private enum Role { Unknown, Lane, Shoulder, Slope }

    public static AssemblyFinding[] Check(AssemblySnapshot snapshot, AssemblyRequirements requirements, double tolerance) =>
        Check(snapshot, requirements, tolerance, CancellationToken.None);

    public static AssemblyFinding[] Check(AssemblySnapshot snapshot, AssemblyRequirements requirements, double tolerance,
        CancellationToken cancellation)
    {
        if (!double.IsFinite(tolerance) || tolerance <= 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
        List<AssemblyFinding> result = [];
        foreach (string issue in snapshot.ReadErrors ?? [])
            result.Add(new("", AssemblyLevel.Error, "Read", issue));
        if (snapshot.Parts.Length == 0)
            result.Add(new("", AssemblyLevel.Error, "Empty", "Assembly không có cấu kiện đọc được."));
        var lookup = new Dictionary<string, AssemblyPart>();
        foreach (var p in snapshot.Parts)
            if (string.IsNullOrWhiteSpace(p.Key) || !lookup.TryAdd(p.Key, p))
                result.Add(new(p.Key, AssemblyLevel.Error, "Key", "Thiếu hoặc trùng định danh cấu kiện."));
        var mapped = requirements.Left != null || requirements.Right != null;
        if (mapped)
        {
            CheckComposition(snapshot, requirements, result);
            if (snapshot.Units != "Meters")
                result.Add(new("", AssemblyLevel.Error, "Units", "Cần mặt cắt theo mét để so quy cách."));
        }
        var visited = new HashSet<string>();
        foreach (var part in snapshot.Parts)
        {
            cancellation.ThrowIfCancellationRequested();
            var role = Identify(part);
            var report = new Report(part.Key, result);
            CheckState(part, role, report);
            if (mapped && part.IsComposer && part.Embedded != true)
                report.Error("Embedded", "Cấu kiện theo quy cách phải nhúng gói PKT.");
            CheckParent(part, lookup, visited, role, tolerance, report);
            var points = CheckGraph(part, role, tolerance, report, cancellation);
            var spec = part.Side == -1 ? requirements.Left : requirements.Right;
            if (role != Role.Unknown) CheckParameters(part, role, points, spec, tolerance, report);
        }
        return result.ToArray();
    }

    private sealed class Report(string key, List<AssemblyFinding> findings)
    {
        public void Info(string code, string message) => findings.Add(new(key, AssemblyLevel.Info, code, message));
        public void Error(string code, string message) => findings.Add(new(key, AssemblyLevel.Error, code, message));
        public void Unchecked(string code, string message) => findings.Add(new(key, AssemblyLevel.Unchecked, code, message));
    }

    // Ánh xạ theo vai trò/mã/tham số, không suy ra phiên bản PKT từ tên cấu kiện.
    private static Role Identify(AssemblyPart p)
    {
        if (!p.IsComposer) return Role.Unknown;
        bool At(int i, string code) => p.Points.Any(pt => pt.Index == i && pt.Codes.Contains(code));
        bool Has(params string[] names) => names.All(p.Parameters.ContainsKey);
        bool lane = At(0, "P_Tim") && At(1, "P_MD") && Has("B_MD", "B_ViaHe", "DocMatDuong", "N1");
        bool shoulder = At(1, "P_Ranh") && At(0, "P_Ranh") && Has("B_Le", "I_Le");
        bool slope = At(1, "P_DinhTaluy") && At(2, "P_ChanTLDap") && Has("DocTaluyDap", "DocTaluyDao");
        return (lane, shoulder, slope) switch
        {
            (true, false, false) => Role.Lane,
            (false, true, false) => Role.Shoulder,
            (false, false, true) => Role.Slope,
            _ => Role.Unknown
        };
    }

    private static void CheckState(AssemblyPart p, Role role, Report report)
    {
        string side = p.Side switch { -1 => "Trái", 1 => "Phải", _ => "Không rõ phía" };
        string kind = !p.IsComposer ? "Không phải SAC" : p.Embedded switch
            { true => "PKT nhúng", false => "PKT ngoài", _ => "PKT chưa rõ" };
        string hook = p.ParentKey == null ? "gốc" : $"cha {p.ParentKey}, P{p.Hook}";
        report.Info("Summary", $"Nhóm {p.Group} • {side} • {kind}: {p.Status} • {hook} • O=({p.X:G9}; {p.Y:G9}) • " +
            $"{p.Points.Length} điểm, {p.Links.Length} Link, {p.Shapes.Length} Shape.");
        if (p.ReadError != null) report.Error("Read", p.ReadError);
        if (p.Side is not (-1 or 1)) report.Unchecked("Side", "Không xác định được phía cấu kiện.");
        if (p.IsComposer && (p.Status != "UpToDate" || p.Embedded == null))
            report.Error("Status", "Không xác minh được trạng thái PKT hiện hành: " + p.Status);
        if (p.OnOffset) report.Unchecked("Offset", "Nhóm trên đường cơ sở lệch: chưa đối chiếu vị trí gốc nhóm.");
        if (role == Role.Unknown) report.Unchecked("Unmapped", "Chưa đối chiếu thông số: thiếu ánh xạ mã điểm và tham số SAC.");
        if (p.Parameters.Count > 0)
            report.Info("Values", string.Join("; ", p.Parameters.Select(v => $"{v.Key}={v.Value:G9}")));
        foreach (var (key, value) in p.Parameters)
        {
            // SAC mặt đường biểu diễn phương đứng bằng độ dốc +∞, không phải kích thước.
            if (role == Role.Lane && key == "Vertical" && double.IsPositiveInfinity(value)) continue;
            if (!double.IsFinite(value)) report.Error("Parameter", $"Tham số {key} không hữu hạn.");
        }
    }

    private static void CheckComposition(AssemblySnapshot s, AssemblyRequirements req, List<AssemblyFinding> findings)
    {
        var report = new Report("", findings);
        if (req.Left == null || req.Right == null)
            report.Error("Composition", "Cần đủ quy cách của cả hai phía.");
        if (s.GroupCount != 2 || s.Parts.Select(p => p.Group).Distinct().Count() != 2)
            report.Error("Groups", "Cần đúng hai nhóm độc lập, mỗi phía một nhóm.");
        if (s.Parts.Length != 6) report.Error("Composition", $"Cần sáu cấu kiện, đọc được {s.Parts.Length}.");
        foreach (int side in new[] { -1, 1 })
        {
            var parts = s.Parts.Where(p => p.Side == side).ToArray();
            string name = side == -1 ? "Trái" : "Phải";
            if (parts.Select(p => p.Group).Distinct().Count() != 1 ||
                !parts.Select(Identify).Order().SequenceEqual(new[] { Role.Lane, Role.Shoulder, Role.Slope }))
                report.Error("Composition", $"{name}: cần một nhóm gồm mặt đường → lề → taluy có đủ ánh xạ.");
        }
    }

    private static void CheckParent(AssemblyPart p, Dictionary<string, AssemblyPart> parts, HashSet<string> visited,
        Role role, double tol, Report report)
    {
        if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) report.Error("Origin", "Gốc không hữu hạn.");
        if (p.ParentKey == null)
        {
            if (!p.OnOffset && (!Near(p.X, 0, tol) || !Near(p.Y, 0, tol)))
                report.Error("HookPosition", "Gốc cấu kiện không trùng gốc Assembly.");
            if (role is Role.Shoulder or Role.Slope || p.Hook != null)
                report.Error("Parent", "Thiếu cha tại điểm gắn.");
            return;
        }
        if (!parts.TryGetValue(p.ParentKey, out var parent))
        {
            report.Error("Parent", "Không tìm được cấu kiện cha trong Assembly.");
            return;
        }
        if (parent.Group != p.Group || parent.Side != p.Side)
            report.Error("Side", "Cấu kiện khác nhóm hoặc khác phía với cha.");
        var point = parent.Points.FirstOrDefault(q => q.Index == p.Hook);
        if (point == null || !Near(p.X, point.X, tol) || !Near(p.Y, point.Y, tol))
            report.Error("HookPosition", $"Thiếu điểm cha P{p.Hook} hoặc gốc con không trùng tọa độ điểm cha.");
        if (role == Role.Lane || (role == Role.Shoulder && Identify(parent) != Role.Lane) ||
            (role == Role.Slope && Identify(parent) != Role.Shoulder))
            report.Error("Parent", "Sai quan hệ tim → mặt đường → lề → taluy.");
        if (role is Role.Shoulder or Role.Slope &&
            (p.Hook != 1 || point == null || (point.X - parent.X) * p.Side <= tol))
            report.Error("OuterHook", "Phải móc vào P1 phía ngoài của cha; không chọn chỉ theo mã điểm.");

        var chain = new HashSet<string>();
        var current = p;
        while (!visited.Contains(current.Key))
        {
            if (!chain.Add(current.Key)) { report.Error("ParentCycle", "Quan hệ cha–con tạo vòng."); break; }
            if (current.ParentKey == null || !parts.TryGetValue(current.ParentKey, out var next)) break;
            current = next;
        }
        visited.UnionWith(chain);
    }

    private static bool Near(double x, double y, double tol) => Math.Abs(x - y) <= tol;

    private static void CheckParameters(AssemblyPart p, Role role, Dictionary<int, AssemblyPoint> points,
        AssemblySideSpec? spec, double tol, Report report)
    {
        var d = p.Parameters;
        void Match(string name, double? wanted)
        {
            if (wanted.HasValue && !Near(d[name], wanted.Value, tol))
                report.Error("Parameter", $"{name}={d[name]:G9}; yêu cầu {wanted:G9}.");
        }
        int edge = role == Role.Slope ? 2 : 1;
        if (!points.TryGetValue(edge, out var end)) { report.Error("Point", $"Thiếu P{edge}."); return; }
        int start = role == Role.Slope ? 1 : 0;
        if (!points.TryGetValue(start, out var head) || !Near(head.X, p.X, tol) || !Near(head.Y, p.Y, tol))
            report.Error("Origin", $"P{start} không trùng gốc hình học cấu kiện.");
        if (!p.Links.Any(link => link.Points.Length == 2 &&
                ((link.Points[0] == start && link.Points[1] == edge) || (link.Points[0] == edge && link.Points[1] == start))))
            report.Error("SurfaceLink", $"Không có liên kết trực tiếp từ P{start} tới P{edge}.");
        if (spec != null && role != Role.Slope)
        {
            var expectedWidth = spec.LaneWidth + (role == Role.Shoulder ? spec.ShoulderWidth : 0);
            var expectedY = spec.LaneWidth * spec.LaneSlope + (role == Role.Shoulder ? spec.ShoulderWidth * spec.ShoulderSlope : 0);
            if (!Near(end.X, p.Side * expectedWidth, tol) || !Near(end.Y, expectedY, tol))
                report.Error("ExtentMismatch", $"Tọa độ mép thực không khớp quy cách tính từ tim: X = {end.X:G9}, Y = {end.Y:G9}.");
        }
        double actual = (end.X - p.X) * p.Side;
        double dy = end.Y - p.Y;
        if (actual <= tol) report.Error("Side", $"P{edge} không nằm ngoài gốc theo phía khai báo.");
        double width, slope;
        if (role == Role.Lane)
        {
            width = d["B_MD"]; slope = d["DocMatDuong"];
            Match("B_MD", spec?.LaneWidth); Match("DocMatDuong", spec?.LaneSlope);
            if (d["B_ViaHe"] != 0) report.Unchecked("Sidewalk", "Chưa đối chiếu trường hợp có vỉa hè.");
            if (d["N1"] != p.Shapes.Length || p.Shapes.Length == 0)
                report.Error("LayerCount", "Số vùng mặt đường không khớp số lớp N1 dương.");
        }
        else if (role == Role.Shoulder)
        {
            width = d["B_Le"]; slope = d["I_Le"];
            Match("B_Le", spec?.ShoulderWidth); Match("I_Le", spec?.ShoulderSlope);
            if (points.Values.Any(q => (q.X - end.X) * p.Side > tol)) report.Error("Geometry", "P1 chưa phải mép lề ngoài.");
        }
        else
        {
            width = actual; slope = -d["DocTaluyDap"];
            Match("DocTaluyDap", spec?.FillSlope); Match("DocTaluyDao", spec?.CutSlope);
            if (d["DocTaluyDap"] <= 0 || d["DocTaluyDao"] <= 0) report.Error("Parameter", "Độ dốc taluy phải dương.");
            report.Info("Layout", "Taluy: chỉ đối chiếu hình đắp hiển thị; không xác định giao địa hình.");
        }
        if (width <= 0 || !Near(width, actual, tol) || !Near(dy, actual * slope, tol) || !Near(dy / actual, slope, tol))
            report.Error("Geometry", $"Hình học P{edge} khác tham số: cần B={width:G9}, i={slope:G9}.");
        report.Info("Measured", $"Đến P{edge}: B thực={actual:G9}, i thực={dy / actual:G9}.");
    }
}
