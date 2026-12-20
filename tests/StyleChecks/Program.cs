using MyFirstProject.Commands.CT.ThongKeStyle;

int passed = 0;
void Check(bool result, string test)
{
    if (!result) throw new Exception(test);
    Console.WriteLine($"OK: {test}");
    passed++;
}

var a = new StyleRow(12, "Surface", "Thử", 0, false, false);
var b = a with { Handle = 15, Group = "Alignment" };
Check(a.Selectable, "Style chưa dùng");
foreach (var row in new[] { a with { Used = true }, a with { Used = null }, a with { HasChildren = true },
         a with { Name = "standard" }, a with { Name = "_No Labels" }, a with { Name = "" },
         a with { Name = "TRẮC DỌC DO THI KHAO SAT" }, a with { Name = "TRAC NGANG KHAO SAT 1-1000" } })
    Check(!row.Selectable && !a.CanRemove(row), $"Chặn {row.Name}: {row.State}");
Check(a.CanRemove(a) && !a.CanRemove(b) && !a.CanRemove(null), "Trùng tên khác nhóm hoặc mất style");
Check(!a.CanRemove(a with { Group = "Pipe" }) && !a.CanRemove(a with { Parent = 5 }) &&
    !a.CanRemove(a with { Name = "Khác" }), "Đổi nhóm, nguồn hoặc tên sau khi chọn");
Check(!b.CanRemove(b with { Used = true }), "Có tham chiếu mới trước lúc xóa");
var filter = new ThongKeStyleOptions("Surface", "THỬ", true);
Check(filter.Matches(a) && !filter.Matches(b) && !filter.Matches(a with { Used = true }), "Lọc theo tên tiếng Việt, nhóm và trạng thái");
Check(new ThongKeStyleOptions().Matches(a with { Used = null }), "Không che dòng không xác định");
Check(StyleRow.IsTemplate(@"C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\CAD file\C3D-GT-2024 - Toi uu.dwg") &&
    StyleRow.IsTemplate(@"X:\C3D-GT-2024 - Toi uu.dwg") && !StyleRow.IsTemplate(@"C:\Test\Ban sao.dwg"), "Khóa tên bản mẫu kể cả trên ổ ảo, cho phép bản sao khác tên");
var remaining = new[] { a, b }.ToDictionary(x => x.Handle);
Check(new StyleReport([b, a], []).MatchesRemaining(remaining), "Cho phép thay đổi thứ tự");
Check(!new StyleReport([a,b], ["Thiếu nhóm"]).MatchesRemaining(remaining), "Chặn quét thiếu nhóm");
Check(!new StyleReport([a,b with { Problem = "Lỗi" }], []).MatchesRemaining(remaining), "Chặn lỗi mới sau xóa");
Check(!new StyleReport([a,a], []).MatchesRemaining(remaining) && !new StyleReport([b], []).MatchesRemaining(remaining),
    "Chặn trùng và mất style ngoài lựa chọn");
Check(!new StyleReport([a,b with { Used = null }], []).MatchesRemaining(remaining), "Chặn mất trạng thái");
Console.WriteLine($"PASS: {passed}");
