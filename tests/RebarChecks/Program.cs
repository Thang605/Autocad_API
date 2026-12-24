using MyFirstProject.Shared.Cad.Rebar2D;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    checks++;
}
void Near(double value, double expected, string field) => Check(Math.Abs(value - expected) < 1e-7, $"{field}: {value} != {expected}");
void Reject(Action action, string why)
{
    try { action(); }
    catch (ArgumentException) { checks++; return; }
    throw new Exception("Không từ chối: " + why);
}

var spec = new BeamSpec(300, 500, 6000, 25, 2, 16, 3, 20, 8, 150, 160, 0, 200);
var b = spec.Layout("D1", 2);
Near(b.Top.Offset, 41, "tim lớp trên");
Near(b.Bottom.Offset, 43, "tim lớp dưới");
Near(b.Bottom.Along.At(1) + b.Bottom.Offset, 150, "thanh giữa");
Near(b.StirrupOffset, 29, "tim đai");
Near(b.Stirrups.At(40), 5942, "phạm vi đai");
Near(b.Stirrups.Pitch, 148.55, "bước thực");
Near(b.Bars[2].LengthMm, 2 * (242 + 442) + 160, "chiều dài 1 đai");
Near(b.Bars[1].LengthMm, 6150, "neo bổ sung");
Near(b.Bars[0].TotalM, 23.8, "tổng dài trên");
Near(b.Bars[0].KgPerM, 1.578336149163512, "đơn trọng D16");
Near(b.Bars[2].TotalCount, 82, "số đai nhân cấu kiện");
Near(Distribution.ByStep(600, 150, 10).Count, 5, "đúng bội số");
Near(Distribution.ByStep(600.0000000001, 150, 10).Count, 5, "nhiễu tọa độ");
Near(Distribution.ByStep(601, 150, 10).Count, 6, "làm tròn lên");
Near(Distribution.ByCount(800, 5, 12).Pitch, 200, "chia đều");
Reject(() => Distribution.ByCount(10, 5, 12), "chồng thanh");
Reject(() => Distribution.ByStep(1000000, 1, 1), "quá nhiều thanh");
Reject(() => Distribution.ByStep(double.NaN, 200, 10), "NaN");
Reject(() => (spec with { Width = 100 }).Layout("D1", 1), "hẹp");
Reject(() => (spec with { Height = 99 }).Layout("D1", 1), "chồng lớp");
Reject(() => (spec with { Length = 50 }).Layout("D1", 1), "ngắn");
Reject(() => spec.Layout(" ", 1), "không tên");
Reject(() => spec.Layout("D1", 0), "không cấu kiện");
var id = Guid.NewGuid();
var first = new BarSet(id, b.Bars);
var second = BarSet.Decode(first.Encode());
var rows = Schedule.Collect([first, second]);
Check(rows.Length == 3 && rows[2].TotalCount == 82, "không trùng ngang + dọc");
Near(rows.Sum(x => x.TotalM), 23.8 + 36.9 + 125.296, "tổng m");
Near(rows.Sum(x => x.WeightKg), (23.8 * 256 + 36.9 * 400 + 125.296 * 64) * Math.PI * 7850 / 4e6, "tổng kg");
Check(Schedule.Collect([first, new BarSet(Guid.NewGuid(), b.Bars)])[0].TotalCount == 8, "hai lần tạo độc lập");
Reject(() => Schedule.Collect([first, new BarSet(id, [b.Bars[0]])]), "trùng ID khác dữ liệu");
Reject(() => BarSet.Decode("dữ liệu lỗi"), "metadata sai");
var other = new Bar("Sàn 1", "A1", "Mẫu", 10, 12, 2, 2750.5);
var fromCad = new BarSet(Guid.NewGuid(), [other]);
Check(BarSet.Decode(fromCad.Encode()).Bars.Single() == other, "Unicode và số lẻ");
Reject(() => (other with { Diameter = -1 }).Validate(), "đường kính âm");
Reject(() => (other with { LengthMm = double.PositiveInfinity }).Validate(), "vô hạn");
var copy = BarSet.Decode(string.Concat(first.Encode().Chunk(200).Select(c => new string(c))));
Check(Schedule.Collect([first, second, copy]).Sum(x => x.TotalCount) == 92, "bản COPY cùng mã");
var table = Schedule.TableRows(rows, true);
Check(table.Count == 9 && table.Skip(1).All(r => r.Length == 11), "kích thước bảng");
Check(table[5][0] == "Tổng Ø8" && table[5][7] == "82" && table[6][0] == "Tổng Ø16" && table[7][0] == "Tổng Ø20", "xếp tổng đường kính");
Check(table[^1][7] == "92" && table[^1][8] == 185.996.ToString("0.000") && table[^1][10] == 178.01.ToString("0.00"), "dòng tổng cộng");
Check(Schedule.TableRows(rows, false).Count == 6, "bỏ tổng theo đường kính");
var different = new BarSet(Guid.NewGuid(), [other with { LengthMm = 3500.5 }]);
var mixed = Schedule.Collect([fromCad, different]);
Check(mixed.Length == 2, "cùng số hiệu, khác chiều dài");
Check(Schedule.TableRows(mixed, true)[^2][7] == "48", "cộng theo đường kính qua nhiều dòng");
Reject(() => Distribution.ByStep(600, 0, 12), "bước bằng 0");
Reject(() => (spec with { TieExtra = -1 }).Layout("D1", 2), "phần cộng âm");
Reject(() => spec.Layout("D1\\P", 1), "mã định dạng CAD");
Reject(() => Schedule.Collect([new BarSet(id, [b.Bars[0], b.Bars[0], b.Bars[2]])]), "trùng 01, thiếu 02");
Reject(() => new BarSet(id, [b.Bars[0]]).Validate(), "một dòng không phải thép mẫu");
Reject(() => new BarSet(id, [b.Bars[0], b.Bars[1] with { Kind = "Trên" }, b.Bars[2]]).Validate(), "sai vị trí");
Reject(() => new BarSet(id, [b.Bars[0], b.Bars[1] with { Members = 1 }, b.Bars[2]]).Validate(), "lệch số CK");
Reject(() => new BarSet(id, [b.Bars[0], b.Bars[1], b.Bars[2] with { Member = "D2" }]).Validate(), "khác tên CK");
Reject(() => Schedule.Collect([first, new BarSet(id, [b.Bars[0] with { Count = 3 }, b.Bars[1], b.Bars[2]])]), "cùng mã, khác bộ hợp lệ");
Check(BarSet.ReadView("CỬA", null) == null, "bỏ qua block thường");
Check(BarSet.ReadView("AT_THEP_TRANG_TRI", null) == null, "không chặn nhầm tên block khác");
foreach (string role in new[] { "NGANG", "DOC", "RAI" })
    Reject(() => BarSet.ReadView($"AT_THEP_{role}_{id:N}", null), "thiếu dữ liệu " + role);
Check(BarSet.ReadView($"AT_THEP_NGANG_{id:N}", first.Encode())?.Id == id, "nguồn ngang hợp lệ");
Check(BarSet.ReadView($"AT_THEP_DOC_{id:N}", first.Encode())?.Id == id, "nguồn dọc hợp lệ");
Check(BarSet.ReadView($"AT_THEP_RAI_{fromCad.Id:N}", fromCad.Encode())?.Id == fromCad.Id, "dãy rải hợp lệ");
Reject(() => BarSet.ReadView($"AT_THEP_RAI_{id:N}", first.Encode()), "sai loại hình chiếu");
Reject(() => BarSet.ReadView($"AT_THEP_DOC_{Guid.NewGuid():N}", first.Encode()), "sai mã bộ");
Reject(() => BarSet.ReadView($"AT_THEP_DOC_{id:N}", first.Encode().Replace("\"02\"", "\"01\"")), "JSON trùng số hiệu");
Console.WriteLine($"Đạt {checks} kiểm tra. D1 × 2: {rows.Sum(x => x.TotalCount)} thanh, {rows.Sum(x => x.TotalM):F3} m, {rows.Sum(x => x.WeightKg):F2} kg.");
