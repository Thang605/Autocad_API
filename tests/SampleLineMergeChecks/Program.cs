using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Commands.CTS.GopNhomCoc;
using static MyFirstProject.Commands.CTS.GopNhomCoc.DuplicateStationPolicy;
using static MyFirstProject.Commands.CTS.GopNhomCoc.MergeActionKind;


int checks = 0;
CheckOverwriteChain();
CheckToleranceAndPriority();
CheckAgainstLinearScan();
Console.WriteLine($"SampleLineMergeChecks: PASS ({checks})");

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

static SampleLineSnapshot Line(int id, double station, bool views = false, string? name = null) => new()
{
    Id = new ObjectId(id), Name = name ?? $"C{id}", Station = station,
    GroupName = $"G{id}", HasSectionViews = views
};

static MergePlan Plan(SampleLineSnapshot[] targets, SampleLineSnapshot[] sources,
    DuplicateStationPolicy policy, double tolerance) => GopNhomCocCore.BuildMergePlan(
        targets, sources, targets.Length == 0 ? MergeTargetMode.NewGroup : MergeTargetMode.ExistingGroup,
        "Đích", policy, tolerance, []);

void CheckOverwriteChain()
{
    var target = Line(1, 10, views: true);
    var a = Line(2, 10.75);
    var b = Line(3, 11.5); // Ngoài dung sai so với đích, vẫn trùng với A.
    var once = Plan([target], [a], DuplicateStationPolicy.Overwrite, 1);
    Check(once.Rows.Count == 1 && once.SkippedCount == 0 && once.OverwriteCount == 1, "T → A: dư dòng đích");
    Check(once.Rows.Single().Note == "Ghi đè cọc đích (lưu ý cọc cũ đang có SectionView)", "Cảnh báo đích");
    var twice = Plan([target], [a, b], DuplicateStationPolicy.Overwrite, 1);
    Check(twice.Rows.Count == 2 && twice.SkippedCount == 1 && twice.OverwriteCount == 1 &&
          twice.TotalResultCount == 1 && twice.KeptTargetCount == 0, "T → A → B: sai tổng");
    var skipped = twice.Rows.Single(r => r.Action == SkipDuplicate);
    Check(skipped.SourceSnapshot == a && skipped.OverwriteTargetId == ObjectId.Null, "A phải nhường ID đích");
    var last = twice.Rows.Single(r => r.Action == MergeActionKind.Overwrite);
    Check(last.SourceSnapshot == b && last.OverwriteTargetId == target.Id &&
          last.Note.Contains("SectionView") && last.Note.Contains(a.GroupName), "B phải kế thừa đích và cảnh báo");
    var moved = Plan([target], [a, b, Line(4, 10)], DuplicateStationPolicy.Overwrite, 1);
    Check(moved.AddNewCount == 1 && moved.OverwriteCount == 1, "Chỉ mục còn giữ vị trí cũ");
    var noTarget = Plan([], [a, b], DuplicateStationPolicy.Overwrite, 1);
    Check(noTarget.OverwriteCount == 0 && noTarget.AddNewCount == 1 && noTarget.SkippedCount == 1,
        "Không được ghi đè đích khi chỉ có nguồn");
}

void CheckToleranceAndPriority()
{
    var target = Line(1, -1);
    var same = Line(2, -1, name: "c1");
    var both = Plan([target], [same], KeepBoth, 0);
    Check(both.RenamedCount == 1 && both.Rows[1].ResolvedName == "c1_2", "Giữ cả hai, trùng tên");
    Check(Plan([target], [same], Skip, -1).SkippedCount == 1, "Dung sai âm phải thành 0");
    Check(Plan([target], [Line(2, Math.BitIncrement(-1))], Skip, 0).SkippedCount == 0, "Khác 1 ULP");
    Check(Plan([target], [Line(2, -.75)], Skip, .25).SkippedCount == 1, "Đúng biên âm");
    Check(Plan([target], [Line(2, Math.BitIncrement(-.75))], Skip, .25).SkippedCount == 0, "Ngoài biên");
    Check(Plan([Line(1, -1e-18)], [Line(2, 1)], Skip, 1).SkippedCount == 1, "Sai số khi trừ sát 0");
    var order = Plan([Line(2, 1.5), Line(1, 0)], [Line(3, 1)], DuplicateStationPolicy.Overwrite, 1);
    Check(order.Rows.Single(r => r.Action == MergeActionKind.Overwrite).OverwriteTargetId == new ObjectId(1),
        "Ưu tiên thứ tự đích sau sắp xếp, không chọn gần nhất");
    var sources = Plan([], [Line(3, 1.5), Line(4, 0), Line(5, .75)], Skip, 1);
    Check(sources.Rows.Single(r => r.Action == SkipDuplicate).Note.Contains("'C3'"), "Ưu tiên nguồn đến trước");
}

void CheckAgainstLinearScan()
{
    var rng = new Random(7543);
    foreach (var policy in Enum.GetValues<DuplicateStationPolicy>())
    foreach (double tol in new[] { -1, 0, .01, .125, .5 })
    for (int trial = 0; trial < 40; trial++)
    {
        // Tên phân biệt để tách kiểm tra chỉ mục khỏi đổi tên. Dữ liệu cố ý trùng và không sắp xếp.
        double Next() => rng.Next(-20, 21) / 8.0 + rng.Next(3) * .005;
        var targets = Enumerable.Range(1, trial % 10).Select(i => Line(i, Next())).ToArray();
        var sources = Enumerable.Range(100, 50).Select(i => Line(i, Next())).ToArray();
        var kept = targets.OrderBy(t => t.Station).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => (Line: t, Target: t.Id, Action: KeepTarget)).ToList();
        foreach (var src in sources)
        {
            int i = kept.FindIndex(e => Math.Abs(e.Line.Station - src.Station) <= Math.Max(0, tol));
            if (i < 0 || policy == KeepBoth) kept.Add((src, ObjectId.Null, AddNew));
            else if (policy == DuplicateStationPolicy.Overwrite)
                kept[i] = (src, kept[i].Target, kept[i].Target == ObjectId.Null ? AddNew : MergeActionKind.Overwrite);
        }
        var plan = Plan(targets, sources, policy, tol);
        var expected = kept.OrderBy(e => e.Line.Station).ThenBy(e => e.Line.Name, StringComparer.OrdinalIgnoreCase)
            .Select(e => (e.Line.Name, e.Action, e.Action == MergeActionKind.Overwrite ? e.Target : ObjectId.Null));
        var actual = plan.Rows.Where(r => r.Action != SkipDuplicate)
            .Select(r => (r.ResolvedName, r.Action, r.OverwriteTargetId));
        Check(expected.SequenceEqual(actual) && plan.TotalResultCount == kept.Count &&
            plan.Rows.Count == sources.Length + plan.KeptTargetCount && plan.SkippedCount == plan.Rows.Count - kept.Count,
            $"Sai khác quét tuyến tính: {policy}, dung sai {tol}, lượt {trial}");
    }
}
