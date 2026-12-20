using System.Diagnostics;
using System.Security.Cryptography;
using MyFirstProject.Commands.CT.TaoCongTrinh;
using MyFirstProject.Shared.Cad;

internal static class ProjectChecks
{
    public static void Run()
    {
        var sandbox = Directory.CreateTempSubdirectory("HoSo-");
        try
        {
            Defaults(sandbox.FullName);
            Paths(sandbox.FullName);
            Redirect(sandbox.FullName);
            Copies(sandbox.FullName);
            Conflicts(sandbox.FullName);
            ChangedSincePreview(sandbox.FullName);
            ExistingNormalizedNames(sandbox.FullName);
        }
        finally { sandbox.Delete(recursive: true); }
    }

    private static void Defaults(string parent)
    {
        var request = new RoadProjectRequest(parent, "Đường số 2");
        var plan = RoadProject.Preview(request);
        Check(plan.CreateCount == 10 && !Directory.Exists(plan.Root), "Xem trước phải không ghi và đủ 10 nhóm");
        var result = RoadProject.Apply(plan, CancellationToken.None);
        Check(result.Success && result.Completed.Count == 10, "Tạo mười nhóm");
        string[] expected = ["01_Phap_ly", "02_Tai_lieu_dau_vao", "03_Khao_sat", "04_Mo_hinh_Civil3D",
            "05_Ban_ve_thiet_ke", "06_Thuyet_minh", "07_Khoi_luong", "08_Du_toan", "09_Ho_so_ban_giao", "10_Luu_tru"];
        Check(expected.All(g => Directory.Exists(Path.Combine(plan.Root, g))), "Sai tên nhóm");
        var existing = RoadProject.Preview(request);
        Check(existing.CreateCount == 0 && existing.Items.Count == 10, "Chạy lại không tạo thư mục trùng");
        Check(RoadProject.Apply(existing, default).Completed.Count == 10, "Báo đủ các mục đã có");
        Directory.Delete(Path.Combine(plan.Root, expected[0]));
        var partial = RoadProject.Preview(request);
        Check(partial.CreateCount == 1, "Chỉ tạo thư mục còn thiếu");
        var cancelled = RoadProject.Apply(partial, new CancellationToken(true));
        Check(cancelled.Cancelled && Directory.GetDirectories(plan.Root).Length == 9, "Hủy phải giữ nguyên thư mục cũ");
    }

    private static void Paths(string parent)
    {
        foreach (var bad in new[] { "", "..", "CON", "NUL.txt", "hồ sơ.", "hồ sơ ", "lPt2.a", "COM¹", "a:b",
                     @"con\dữ liệu", @"..\khác", @"a\..\b", @"a\D:\mới", @"\\server\share", parent })
            Throws(() => OutputPaths.Child(parent, bad), bad);
        var path = OutputPaths.Child(parent + "\\", "mới/nhánh/tệp.dwg");
        Check(path == Path.Combine(parent, "mới", "nhánh", "tệp.dwg"), "Sai đường dẫn lồng nhau");
        OutputPaths.RequireNew(path);
        var file = Write(parent, "hồ sơ.txt", "gốc");
        Throws(() => OutputPaths.RequireNew(file), "đã có tệp");
        Throws(() => OutputPaths.RequireNew(parent), "đã có thư mục");
        Throws(() => OutputPaths.Child(parent, @"hồ sơ.txt\mới"), "tệp ở giữa");
        Throws(() => OutputPaths.RequireNew(Path.Combine(parent, "CON.txt")), "thiết bị ở đích");
        Throws(() => RoadProject.Preview(new(parent, "a/b")), "tên công trình nhiều cấp");
        Throws(() => RoadProject.Preview(new(parent, "dự án") { Groups = ["Nhóm", "NHÓM"] }), "trùng tên nhóm");
        Throws(() => RoadProject.Preview(new(parent, "dự án") { Groups = ["../khác"] }), "thoát nhóm");
    }

    private static void Redirect(string parent)
    {
        var request = new RoadProjectRequest(parent, "Mới") { Groups = ["A"] };
        var plan = RoadProject.Preview(request);
        string outside = Directory.CreateDirectory(plan.Root + "-khác").FullName;
        var info = new ProcessStartInfo("cmd.exe") { WorkingDirectory = parent, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "/d", "/c", "mklink", "/J", "Mới", "Mới-khác" }) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Check(process.ExitCode == 0 && new DirectoryInfo(plan.Root).LinkTarget != null, "Không tạo được junction thử");
        try
        {
            Throws(() => OutputPaths.Child(parent, @"Mới\A\a.txt"), "chuyển hướng giữa đường dẫn");
            Throws(() => OutputPaths.Child(plan.Root, "A"), "chuyển hướng tại gốc");
            Throws(() => OutputPaths.RequireNew(Path.Combine(plan.Root, "a.txt")), "đích qua liên kết");
            Check(!RoadProject.Apply(plan, default).Success && !Directory.EnumerateFileSystemEntries(outside).Any(),
                "Không ghi qua liên kết xuất hiện sau khi xem");
        }
        finally { Directory.Delete(plan.Root); }
    }

    private static void Copies(string parent)
    {
        var a = Write(parent, "đo.ntd", "dữ liệu 1");
        var b = Write(parent, "trùng.ntd", "dữ liệu 1");
        var request = new RoadProjectRequest(parent, "Thử sao chép")
        {
            Groups = ["Khảo sát", "Bàn giao"],
            Files = [new(a, "Khảo sát"), new(b, "Khảo sát"), new(b, "Bàn giao")]
        };
        var plan = RoadProject.Preview(request);
        var files = plan.Items.Where(i => i.Source != null).ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a)));
        Check(files.Length == 3 && files.All(i => i.Hash == hash), "Dấu SHA-256 từng tệp");
        Check(plan.CopyCount == 2 && files[1].Kind == ProjectAction.Skip, "Bỏ trùng nội dung, không phụ thuộc tên");
        Check(files[2].Warning != null && !plan.HasConflicts, "Trùng khác nhóm chỉ cảnh báo");
        Check(RoadProject.Apply(plan, default).Success, "Không sao chép được");
        var copy = Path.Combine(plan.Root, "Khảo sát", "đo.ntd");
        Check(File.ReadAllText(copy) == "dữ liệu 1" && File.Exists(a) && File.Exists(b), "Giữ nguyên tệp gốc");
        Check(Directory.GetFiles(plan.Root, "*", SearchOption.AllDirectories).Length == 2, "Chỉ sao chép tệp đã chọn");
        var repeat = RoadProject.Preview(request);
        Check(repeat.CopyCount == 0 && !repeat.HasConflicts, "Bỏ qua bản trùng đã có");
        var other = RoadProject.Preview(request with { Groups = ["Khảo sát", "Lưu"], Files = [new(b, "Lưu")] });
        Check(other.CopyCount == 1 && other.Items.Last().Warning != null, "Cảnh báo trùng với nhóm cũ");
        File.WriteAllText(copy, "dữ liệu 2");
        Check(RoadProject.Preview(request).HasConflicts, "Cùng tên khác nội dung tại đích");
    }

    private static void Conflicts(string parent)
    {
        var a = Write(parent, "a.txt", "gốc");
        var b = Write(Directory.CreateDirectory(Path.Combine(parent, "khác")).FullName, "A.txt", "mới");
        var request = new RoadProjectRequest(parent, "Lỗi") { Groups = ["A"], Files = [new(a, "A"), new(b, "A")] };
        var plan = RoadProject.Preview(request);
        Check(plan.HasConflicts && !RoadProject.Apply(plan, default).Success && !Directory.Exists(plan.Root),
            "Hai nguồn cùng đích khác nội dung phải chặn trước mọi thay đổi");
        foreach (var ext in new[] { ".dwl", ".DWL2" })
        {
            var file = Write(parent, "khóa" + ext, "khóa");
            Check(RoadProject.Preview(request with { Files = [new(file, "A")] }).HasConflicts, "Không nhập " + ext);
            Throws(() => OutputPaths.RequireNew(Path.Combine(parent, "mới" + ext)), ext);
        }
        var dwg = Write(parent, "khóa.dwg", "đang mở");
        Check(RoadProject.Preview(request with { Files = [new(dwg, "A")] }).HasConflicts, "Từ chối DWG đang khóa");
        Check(RoadProject.Preview(request with { Files = [new(a, "B")] }).HasConflicts, "Không tự gán nhóm không tồn tại");
        using var exclusive = File.Open(a, FileMode.Open, FileAccess.Read, FileShare.None);
        Check(RoadProject.Preview(request with { Files = [new(a, "A")] }).HasConflicts, "Không đọc được nguồn");
    }

    private static void ChangedSincePreview(string parent)
    {
        var source = Write(parent, "bình đồ.dwg", "ABC");
        var request = new RoadProjectRequest(parent, "Đối chiếu") { Groups = ["A"], Files = [new(source, "A")] };
        var plan = RoadProject.Preview(request);
        var target = plan.Items.Last().Target;
        File.WriteAllText(source, "XYZ");
        Check(!RoadProject.Apply(plan, default).Success && !File.Exists(target), "Nguồn đổi cùng kích thước");
        File.WriteAllText(source, "ABC");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        plan = RoadProject.Preview(request);
        var sidecar = Path.ChangeExtension(target, ".dwl2");
        File.WriteAllText(sidecar, "khóa");
        Throws(() => OutputPaths.RequireNew(target), "khóa DWG đích");
        Check(!RoadProject.Apply(plan, default).Success && !File.Exists(target), "Khóa xuất hiện sau khi duyệt");
        File.Delete(sidecar);
        File.WriteAllText(target, "giữ nguyên");
        Check(!RoadProject.Apply(plan, default).Success && File.ReadAllText(target) == "giữ nguyên", "Không ghi đè");
        Check(Directory.GetFiles(Path.GetDirectoryName(target)!).Length == 1, "Không để tệp tạm");
    }

    private static void ExistingNormalizedNames(string parent)
    {
        var request = new RoadProjectRequest(parent, "Chuẩn hóa") { Groups = ["A"] };
        var dir = Directory.CreateDirectory(Path.Combine(parent, request.Name, "A")).FullName;
        var existing = Write(dir, "địa hình.txt".Normalize(System.Text.NormalizationForm.FormD), "bản khác dài hơn");
        var source = Write(parent, "địa hình.txt", "mới");
        var conflict = RoadProject.Preview(request with { Files = [new(source, "A")] });
        Check(conflict.HasConflicts && conflict.Items.Any(i => i.Kind == ProjectAction.Conflict && i.Row == 1),
            "Đích đã có tên tương đương Unicode nhưng khác độ dài nội dung phải báo xung đột tại đúng dòng");
        Check(!RoadProject.Apply(conflict, default).Success && File.ReadAllText(existing) == "bản khác dài hơn",
            "Không chép thêm tên tương đương Unicode");
    }

    private static string Write(string folder, string name, string value)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, value);
        return path;
    }

    private static void Check(bool success, string description)
    {
        if (!success) throw new InvalidOperationException(description);
    }

    private static void Throws(Action action, string description)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Chưa từ chối: " + description);
    }
}
