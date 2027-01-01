using Civil3DCsharp;

// Chạy tại gốc checkout. Các kiểm tra tích hợp tĩnh không thay thế chạy Civil 3D.
const string prefix = "MyFirstProject/Civil Tool/28.CTC_TaoCooridor_DuongDoThi_RePhai";
var validation = File.ReadAllText(prefix + ".Validation.cs");
var build = File.ReadAllText(prefix + ".CorridorBuild.cs");
var command = File.ReadAllText(prefix + ".cs");
int failures = 0;
void Check(bool ok, string label)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {label}");
    if (!ok) failures++;
}
Check(!validation.Contains("pairs.Any(pair => pair.AlignmentId == turnAlignmentId)"), "Không loại Region thứ hai vì trùng Alignment");
Check(!build.Contains("Baselines.Remove("), "Không xóa Baseline cũ");
Check(build.Contains("SetFrequencySection(added, frequencyDistance: 2, curveDistance: 1);") &&
      build.Contains(".FrequencyAlongCurves = curveDistance;"), "Chỉ đường cong nằm của Region mới có bước 1 m");
foreach (string kind in new[] { "Tangents", "ProfileCurves", "Spirals", "TargetCurves" })
    Check(build.Contains($".FrequencyAlong{kind} = frequencyDistance;"), $"Giữ bước chung 2 m cho {kind}");
Check(!command.Contains("firstPolyline.Id"), "Không lấy đường biên đầu tiên thay danh sách Region");
Check(command.Contains("VerifyRegionTargets(") && command.IndexOf("VerifyRegionTargets(", StringComparison.Ordinal) > command.IndexOf(".Rebuild()", StringComparison.Ordinal), "Đọc lại đúng Polyline sau Rebuild");
var layout = File.ReadAllText("MyFirstProject/Civil Tool/CorridorRePhai_InputForm.Layout.cs");
Check(!validation.Contains("PromptIntervals") && !validation.Contains("GetDouble(") && !layout.Contains("kết thúc chia"),
    "Không hỏi lý trình chia Region trên dòng lệnh hoặc form");
Check(!build.Contains("Count > 1 ? 1 : 0") && !build.Contains("AlignmentLine line =>"),
    "Không lấy mặc định phần tử thứ hai hoặc dùng đoạn thẳng làm cung");
Check(build.Contains("GetEntityByOrder(i)") && build.Contains("is AlignmentArc") &&
      build.Contains("is AlignmentSubEntityArc"), "Đọc theo chiều tuyến, kể cả cung trong nhóm hình học");
var whole = new TurnInterval(110.25, 151.875);
TurnInterval[] parts = [new(110.25,121.5), new(121.5,136.125), new(136.125,151.875)];
var arc = new TurnInterval(25.123456789, 34.349876543);
var later = new TurnInterval(70, 82);
TurnInterval First(params TurnInterval?[] entities) =>
    TurnInterval.FirstArc(entities.Length, i => entities[i], "Tuyến thử");
Check(First(arc) == arc, "Một cung duy nhất, giữ đủ số lẻ");
Check(First(arc, null, later) == arc, "Tuyến bắt đầu bằng cung");
Check(First(null, arc, null) == arc, "Thẳng - cong - thẳng");
Check(First(null, null, null, arc, later) == arc, "Nhiều phần tử trước cung đầu tiên");
Check(First(whole, arc) == whole, "Theo thứ tự hình học, không sắp lại theo giá trị lý trình");
Check(TurnInterval.FirstArc(3, i => i switch { 0 => null, 1 => arc, _ => throw new Exception("Đọc thừa cung sau") }, "Tuyến") == arc,
    "Dừng ngay khi gặp cung đầu tiên");
foreach (var (label, input) in new (string, TurnInterval?[])[] {
    ("Tuyến rỗng", []), ("Không có cung", [null, null]), ("Hai đầu trùng", [new TurnInterval(7, 7), later]),
    ("Lý trình ngược", [new TurnInterval(10, 9), later]), ("Đầu không xác định", [new TurnInterval(double.NaN, 9)]),
    ("Cuối vô hạn", [new TurnInterval(10, double.PositiveInfinity)]) })
{
    try { First(input); Check(false, label); }
    catch (InvalidOperationException ex) { Check(ex.Message.Contains("Tuyến thử"), label + ": báo đúng tuyến và dừng"); }
}

Check(!parts[0].Overlaps(parts[1]) && whole.Overlaps(parts[1]), "Phân biệt tiếp giáp và chồng lấn");
var selected = new[] { (region: parts[0], edge: "PL-A"), (region: parts[2], edge: "PL-C") };
var current = parts.ToDictionary(r => r, r => new[] { "TIM", "EG", "PL-CŨ", "ĐỎ" });
int[] groups = [0, 2, 3, 1];
foreach (var pair in selected)
    foreach (int i in RegionTargetPlan.Rows(groups, existing: true))
        current[pair.region][i] = pair.edge;
Check(current[parts[0]].SequenceEqual(new[] { "TIM", "EG", "PL-A", "ĐỎ" }) && current[parts[2]][2] == "PL-C", "Biên riêng, giữ Target khác");
Check(current[parts[1]][2] == "PL-CŨ", "Bỏ qua Region giữa không dịch Polyline");
Check(RegionTargetPlan.Rows([3, -1, 0, 3], existing: false).SequenceEqual(new[] {0, 2, 3}), "Region mới dùng cả cấu hình chung và biên riêng");
Check(RegionTargetPlan.Rows([3, -1, 0, 3], existing: true).SequenceEqual(new[] {0, 3}), "Cập nhật đủ các dòng chọn biên");
Check(RegionTargetPlan.Matches(new[] { "PL-A" }, "PL-A") && !RegionTargetPlan.Matches(new[] {"PL-A", "PL-C"}, "PL-A") && !RegionTargetPlan.Matches(new[] {"PL-A"}, "PL-C") && !RegionTargetPlan.Matches(Array.Empty<string>(), "PL-A"), "Phát hiện nhầm biên, thiếu biên hoặc trộn nhiều biên");
var inputForm = File.ReadAllText("MyFirstProject/Civil Tool/CorridorRePhai_InputForm.cs");
Check(!inputForm.Contains("if (string.Equals(cmbTargetAlignment1.SelectedItem") &&
    validation.Contains("choices.Any(c => !c.Existing)") && validation.Contains("form.TargetAlignment1Id == form.TargetAlignment2Id"),
    "Chỉ bắt buộc hai tim khác nhau khi có Region mới");
Check(validation.Contains("region.AssemblyId != assemblyId") && validation.Contains("if (existing.Count > 0)") &&
    validation.Contains("ThenBy(c => c.Range.Start)"), "Tìm Region đúng Assembly theo lý trình, không chia lại Region cũ");
return failures == 0 ? 0 : 1;
