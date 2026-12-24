using System.Text.Json;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

int checks = 0;
void Expect(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    ++checks;
}
void Reject(Action act, string name)
{
    try { act(); }
    catch (ArgumentException) { ++checks; return; }
    throw new Exception(name);
}
Expect(Offsets("1; 0,5;2.5").SequenceEqual([1.0, 1.5, 4.0]), "Cộng dồn offset");
foreach (var bad in new[] {"", "1;0", "-2", "1;;2", "NaN", "1;2m", "1,2,3", new string(';', 600)})
    Reject(() => Offsets(bad), "Khoảng sai: " + bad);
Expect(Stations([3, 1, 1 + 1e-9, 2, 1, 3]).SequenceEqual([1.0, 2, 3]), "Giao trùng");
Expect(Slope(10, -2.5, true) == (-10d,-.25d), "Dốc xuống trái");
Expect(Slope(20, 1, false) == (20d,.2d), "Dốc lên phải");
Expect(Level(5, 1200, 1000, .001, 3) == "+5.200", "Cao độ mm");
Expect(Level(0, 99.99999, 100, 1, 2) == "±0.00", "Không có âm 0");
Expect(Level(0, -1.25, 0, 1, 2) == "-1.25", "Cao độ âm");
var bars = Bars(300, 500, 25, 8, 16, 3);
Expect(bars.Length == 6 && bars[0] == (41d,41d) && bars[^1] == (259d,459d), "Lớp bảo vệ tới mép đai");
Reject(() => Bars(100, 500, 25, 8, 16, 5), "Thép chồng nhau");
Reject(() => Bars(300, 80, 25, 8, 16, 3), "Không đủ cao");
Expect(Ticks(10, 2, false) == 6 && Ticks(10, 2, true) == 5, "Không lặp vạch khép kín");
Reject(() => Ticks(1e10, .001, false), "Chặn quá nhiều vạch");
Expect(ScaleFromName("1-1000", .1) == 1000 && ScaleFromName("T27_1-100", 1) == 100, "Tỷ lệ từ tên");
Expect(ScaleFromName("Standard", .05) == 50, "Tỷ lệ từ Dimscale");
Expect(DetailFactor(1, 5) == .2 && DetailFactor(1000, 4) == 250, "Giữ số đo chi tiết");
Expect(Math.Abs(PresentationRatio(1000, 100) * .2 - .02) < 1e-9, "Tỷ lệ hatch AR-CONC");
Expect(PresentationRatio(50, 100) == 2, "Tăng tỷ lệ trình bày");
Expect(!InPlane(0, 5, 5) && !InPlane(0, 0, .1) && InPlane(5, 5, 5), "Không phóng sai mặt phẳng");
var root = Path.Combine(Directory.GetCurrentDirectory(), "MyFirstProject");
using var menu = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "Menu form", "ToolPalette.json")));
var category = menu.RootElement.GetProperty("categories").EnumerateArray().Single(c => c.GetProperty("name").GetString()!.EndsWith("Vẽ nhanh 2D"));
var commands = category.GetProperty("commands");
Expect(commands.GetArrayLength() == 14, "14 công cụ");
string aliases = File.ReadAllText(Path.Combine(root, "My Lisp", "CAD", "VeNhanh2D.lsp"));
foreach (var row in commands.EnumerateArray())
{
    string name = row.GetProperty("command").GetString()!;
    string key = row.GetProperty("label").GetString()![1..3];
    Expect(aliases.Contains($"(\"{key}\" \"{name}\")"), key);
    string dir = Path.Combine(root, "Commands", "AT", name[3..].Replace("_", ""));
    Expect(File.ReadAllText(Path.Combine(dir, name + ".Command.cs")).Contains($"[CommandMethod(\"{name}\")]"), name);
}
Console.WriteLine($"Đạt {checks} kiểm tra vẽ nhanh.");
