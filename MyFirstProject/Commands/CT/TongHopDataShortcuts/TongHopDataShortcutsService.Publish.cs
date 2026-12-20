using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Cad;
using DS = Autodesk.Civil.DataShortcuts.DataShortcuts;
using Manager = Autodesk.Civil.DataShortcuts.DataShortcuts.DataShortcutManager;
using static MyFirstProject.Commands.CT.TongHopDataShortcuts.ShortcutRules;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal static partial class TongHopDataShortcutsService
{
    private static void ProcessDrawing(Database db, ShortcutRequest request, ShortcutResponse response, string dir)
    {
        var civil = CivilDocument.GetCivilDocument(db);
        var units = civil.Settings.DrawingSettings.UnitZoneSettings;
        Need(db.Insunits == UnitsValue.Meters && units.DrawingUnits.ToString() == "Meters", "Bản vẽ phải dùng mét.");
        response.Zone = units.CoordinateSystemCode?.Trim() ?? "";
        if (request.Phase == ShortcutPhase.Scan)
        {
            response.Items = ReadItems(db, civil, false);
            return;
        }
        var plan = request.Plan!;
        Need(Eq(response.Zone, plan.Job.Catalog.Zone), "Hệ tọa độ không khớp nguồn.");
        if (request.Phase is ShortcutPhase.Inspect or ShortcutPhase.Compose or ShortcutPhase.Create)
        {
            response.Items = ReadItems(db, civil, true);
            if (request.Phase == ShortcutPhase.Inspect && plan.Job.Options.Create)
            {
                _ = RecoveryPoint();
                OutputPaths.RequireNew(plan.Job.ProjectPath);
                Need(response.Items.Length == 0 && string.IsNullOrEmpty(DS.GetAssociateShortcutProjectIdFromDrawing(db)),
                    "Dự án mới cần mẫu sạch chưa gắn dự án.");
                return;
            }
            Compare(request.Phase == ShortcutPhase.Inspect ? response.Items : plan.Background, response.Items);
        }
        WithProject(request, response, dir, id =>
        {
            if (request.Phase == ShortcutPhase.Create) return;
            var association = DS.GetAssociateShortcutProjectIdFromDrawing(db);
            if (request.Phase == ShortcutPhase.Verify)
            {
                Need(Eq(association, id), "DWG mở lại không thuộc đúng dự án.");
                Compare(plan.Expected, ReadItems(db, civil, true));
                return;
            }
            bool source = request.Phase is ShortcutPhase.Publish or ShortcutPhase.Validate;
            Need(source || Eq(association, id) || (response.Items.Length == 0 && string.IsNullOrEmpty(association)),
                "Nền không thuộc dự án đã chọn.");
            DS.AssociateDSProject(id, db, false);
            Need(Eq(DS.GetAssociateShortcutProjectIdFromDrawing(db), id), "Không gắn được dự án trong bộ nhớ.");
            if (source) Publish(db, civil, request, dir);
            else BuildReferences(db, civil, request, response, dir);
        });
    }

    private static (string Working, string Project, string Id) RecoveryPoint()
    {
        string previous = DS.GetWorkingFolder(), old = DS.GetCurrentProjectFolder();
        Need(Directory.Exists(previous) && !string.IsNullOrWhiteSpace(old) &&
            Directory.Exists(Path.Combine(previous, old, "_Shortcuts")),
            "Không thể phục hồi dự án ban đầu. Chọn một dự án khả dụng trong Civil 3D trước.");
        var oldId = DS.GetDSProjectId(Path.Combine(previous, old));
        Need(!string.IsNullOrWhiteSpace(oldId), "Không xác minh được mã dự án ban đầu.");
        return (previous, old, oldId);
    }

    private static void WithProject(ShortcutRequest request, ShortcutResponse response, string dir, Action<string> work)
    {
        var plan = request.Plan!;
        var job = plan.Job;
        var opt = job.Options;
        var (previous, old, oldId) = RecoveryPoint();
        File.WriteAllText(Path.Combine(dir, "switch"), Path.Combine(previous, old));
        try
        {
            DS.SetWorkingFolder(opt.Working);
            Need(SamePath(DS.GetWorkingFolder(), opt.Working), "Sai thư mục làm việc.");
            if (request.Phase == ShortcutPhase.Create)
            {
                ChildCheckpoint(dir);
                OutputPaths.RequireNew(job.ProjectPath);
                File.WriteAllText(Path.Combine(dir, "creating"), job.ProjectPath);
                DS.CreateProjectFolder(opt.Project, opt.Project, true);
            }
            else if (!Eq(DS.GetCurrentProjectFolder(), opt.Project)) DS.SetCurrentProjectFolder(opt.Project);
            string id = DS.GetDSProjectId(job.ProjectPath);
            Need(!string.IsNullOrWhiteSpace(id) && Eq(DS.GetCurrentProjectFolder(), opt.Project) &&
                SamePath(DS.GetWorkingFolder(), opt.Working) && Directory.Exists(Path.Combine(job.ProjectPath, "_Shortcuts")) &&
                (request.Phase is ShortcutPhase.Inspect or ShortcutPhase.Create || Eq(id, plan.ProjectId)),
                "Sai danh tính dự án: " + job.ProjectPath);
            response.ProjectId = id;
            ChildCheckpoint(dir);
            work(id);
        }
        finally
        {
            try
            {
                if (!Eq(DS.GetWorkingFolder(), previous)) DS.SetWorkingFolder(previous);
                if (!Eq(DS.GetCurrentProjectFolder(), old)) DS.SetCurrentProjectFolder(old);
                Need(SamePath(previous, DS.GetWorkingFolder()) && Eq(old, DS.GetCurrentProjectFolder()) &&
                    Eq(oldId, DS.GetDSProjectId(Path.Combine(previous, old))), "Không khớp sau phục hồi.");
            }
            catch (Exception ex)
            {
                response.RestoreError = Path.Combine(previous, old) + ": " + ex.Message;
                File.WriteAllText(Path.Combine(dir, "restore.error"), response.RestoreError);
            }
        }
    }

    private static ShortcutKey[] Pending(ShortcutPlan plan, string file) => plan.Steps
        .Where(s => s.Action == ShortcutAction.Publish && SamePath(s.Item.Key.Source, file))
        .Select(s => s.Item.Key).ToArray();

    private static void Publish(Database db, CivilDocument civil, ShortcutRequest request, string dir)
    {
        var plan = request.Plan!;
        var expected = plan.Expected.Where(i => SamePath(i.Key.Source, request.Drawing)).ToArray();
        if (expected.Length == 0) return;
        var local = ReadItems(db, civil, false);
        Compare(expected, local.Where(i => expected.Any(x => Same(x.Key, i.Key))).ToArray());
        var pending = Pending(plan, request.Drawing);
        bool ok = false;
        var manager = DS.CreateDataShortcutManager(ref ok);
        try
        {
            Need(ok && manager != null, "Không mở được trình quản lý Data Shortcuts.");
            // Civil 2027 báo lỗi nếu đếm danh mục trước lần phát hành đầu tiên.
            // Chỉ bỏ phép đếm ở dự án vừa tạo, chỉ có tệp lịch sử, chưa có XML đối tượng.
            string folder = Path.Combine(plan.Job.ProjectPath, "_Shortcuts");
            bool firstPublish = plan.Job.Options.Create && plan.Background.Length == 0 &&
                plan.Steps.All(s => s.Action == ShortcutAction.Publish) &&
                Directory.EnumerateFiles(folder, "*.xml", SearchOption.AllDirectories)
                    .Select(file => Path.GetRelativePath(folder, file)).SequenceEqual(["ShortcutsHistory.xml"], StringComparer.OrdinalIgnoreCase);
            var indices = new HashSet<int>();
            foreach (var item in expected)
            {
                var key = item.Key;
                var matches = Enumerable.Range(0, manager!.GetExportableItemsCount()).Where(i =>
                {
                    var entry = manager.GetExportableItemAt(i);
                    return entry.DSEntityType.ToString() == key.Kind.ToString() && Eq(entry.Name, key.Name);
                }).ToArray();
                Need(matches.Length == 1, "Không xác định duy nhất đối tượng xuất: " + key);
                int index = matches[0];
                bool publish = pending.Any(k => Same(key, k));
                Need(manager.IsItemAtIndexAlreadyPublished(index) == !publish &&
                    (firstPublish ? publish : (PublishedIndex(manager, key) >= 0) == !publish), "Xung đột trạng thái phát hành: " + key);
                if (publish) indices.Add(index);
            }
            foreach (int index in indices) manager!.SetSelectItemAtIndex(index, true);
            Need(indices.SetEquals(manager!.GetCurrentlySelectedItemsIndexList()),
                "Civil chọn thêm hoặc thiếu phụ thuộc. Kiểm tra tim mẹ, mặt, profile và nhóm cọc đã đánh dấu.");
            if (request.Phase != ShortcutPhase.Publish) return;
            Need(indices.Count != 0 && indices.Count == pending.Length && !manager.HasExpired(), "Lựa chọn xuất hết hiệu lực.");
            var opt = plan.Job.Options;
            Need(Eq(DS.GetCurrentProjectFolder(), opt.Project) && SamePath(DS.GetWorkingFolder(), opt.Working) &&
                Eq(plan.ProjectId, DS.GetDSProjectId(plan.Job.ProjectPath)) && ProjectStamp(plan.Job) == plan.ProjectStamp,
                "Dự án đã thay đổi trước khi phát hành.");
            CheckFiles(plan.Inputs.Where(i => !SamePath(i.Path, request.Drawing)), opt.Output);
            ChildCheckpoint(dir);
            File.WriteAllText(Path.Combine(dir, "saving"), request.Drawing);
            Need(DS.SaveDataShortcutManager(ref manager), "Civil không xác nhận lưu shortcut.");
            File.WriteAllText(Path.Combine(dir, "saved"), request.Drawing);
        }
        finally { manager?.Dispose(); }
    }

    // PublishedItem không có handle. Chỉ dùng tên để tìm ứng viên; kiểm khóa thật qua GetReferenceInfo.
    private static int PublishedIndex(Manager manager, ShortcutKey key)
    {
        int found = -1;
        for (int i = 0; i < manager.GetPublishedItemsCount(); i++)
        {
            var entry = manager.GetPublishedItemAt(i);
            if (entry.DSEntityType.ToString() != key.Kind.ToString() || !Eq(key.Name, entry.Name)) continue;
            Need(found < 0 && !entry.IsBroken && key.Name == entry.Name &&
                Eq(Path.GetFileName(entry.SourceFileName), Path.GetFileName(key.Source)),
                "Xung đột hoặc shortcut hỏng: " + key);
            if (Path.IsPathFullyQualified(entry.SourceLocation))
            {
                string source = Eq(Path.GetFileName(entry.SourceLocation), entry.SourceFileName)
                    ? entry.SourceLocation : Path.Combine(entry.SourceLocation, entry.SourceFileName);
                Need(SamePath(source, key.Source), "Xung đột đường dẫn nguồn: " + key);
            }
            found = i;
        }
        return found;
    }

    private static void BuildReferences(Database db, CivilDocument civil, ShortcutRequest request, ShortcutResponse response, string dir)
    {
        var plan = request.Plan!;
        bool inspect = request.Phase == ShortcutPhase.Inspect;
        var background = response.Items;
        var keys = background.Select(i => i.Key).ToArray();
        var ordered = inspect ? Order(request.Selected!, background) : plan.Steps.Select(s => s.Item).ToArray();
        List<ShortcutItem> expected = [.. background];
        bool ok = false;
        using (var manager = DS.CreateDataShortcutManager(ref ok))
        {
            Need(ok && manager != null, "Không đọc được dự án Data Shortcuts.");
            foreach (var key in keys) Need(PublishedIndex(manager!, key) >= 0, "Thiếu shortcut của nền: " + key);
            foreach (var item in ordered)
            {
                ChildCheckpoint(dir);
                var key = item.Key;
                int index = PublishedIndex(manager!, key);
                if (index < 0 && inspect) continue;
                Need(index >= 0, "Chưa phát hành: " + key);
                if (Decide(key, [key], keys) == ShortcutAction.Keep) continue;
                using var added = manager!.CreateReference(index, db);
                Need(added.Count > 0, "Không tạo được tham chiếu: " + key);
                expected.Add(item);
            }
        }
        var actual = ReadItems(db, civil, true);
        Compare(expected.ToArray(), actual);
        response.Published = actual.Select(i => i.Key).ToArray();
        // Inspect chỉ tạo thử trong RAM, thoát không lưu. Compose mới được phép QSAVE bản sao.
        if (!inspect) Compare(plan.Expected, actual);
    }
}
