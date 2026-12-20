using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using CD = Autodesk.Civil.DatabaseServices;
using CR = Autodesk.Civil.Runtime;

namespace MyFirstProject.Shared.Civil;

/// <summary>Đọc dữ liệu bố trí đã có; không chạy lại, mở tệp hoặc nạp mã của cấu kiện.</summary>
public static class AssemblyReader
{
    public static AssemblySnapshot Read(Database db, Transaction tr, ObjectId id)
    {
        if (!PersistentState.IsAlive(id, db) || tr.GetObject(id, OpenMode.ForRead) is not CD.Assembly assembly)
            throw new InvalidOperationException("Assembly không còn hợp lệ trong bản vẽ đã chọn.");
        List<AssemblyPart> parts = [];
        List<string> errors = [];
        var origin = assembly.Location;
        int count = 0;
        void ReadGroups(CD.AssemblyGroupCollection groups, bool offset)
        {
            foreach (CD.AssemblyGroup group in groups)
            {
                count++;
                try
                {
                    string title = $"{count}: {group.Name}";
                    var ids = group.GetSubassemblyIds();
                    if (ids.Count == 0) errors.Add($"Nhóm {title} rỗng.");
                    foreach (ObjectId child in ids)
                    {
                        try
                        {
                            if (!PersistentState.IsAlive(child, db) || tr.GetObject(child, OpenMode.ForRead) is not CD.Subassembly sub)
                                throw new InvalidOperationException("Định danh cấu kiện không hợp lệ.");
                            if (!sub.HasParentAssembly || sub.AssemblyId != id)
                                errors.Add($"{title}: {child.Handle} không thuộc Assembly đã chọn.");
                            parts.Add(ReadPart(sub, origin, title, offset));
                        }
                        catch (Exception e) { errors.Add($"Nhóm {title}, cấu kiện {child}: {e.Message}"); }
                    }
                }
                catch (Exception e) { errors.Add($"Không đọc đủ nhóm {count}: {e.Message}"); }
            }
        }
        ReadGroups(assembly.Groups, false);
        try
        {
            foreach (CD.OffsetAssembly offset in assembly.OffsetAssemblies)
                ReadGroups(offset.Groups, true);
        }
        catch (Exception e) { errors.Add("Không kiểm được nhóm lệch: " + e.Message); }
        string units = CivilDocument.GetCivilDocument(db).Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString();
        if (db.Insunits.ToString() != units) errors.Add($"Khác đơn vị AutoCAD ({db.Insunits}) và Civil ({units}); không tự quy đổi.");
        return new(assembly.Name, parts.ToArray(), count, errors.ToArray(), units);
    }

    private static AssemblyPart ReadPart(CD.Subassembly sub, Point3d center, string group, bool offset)
    {
        List<string> errors = [];
        T ReadField<T>(string name, Func<T> get, T fallback)
        {
            try { return get(); }
            catch (Exception ex) { errors.Add($"{name}: {ex.Message}"); return fallback; }
        }
        var key = sub.ObjectId.Handle.ToString();
        var name = ReadField("Tên", () => sub.Name, key);
        var origin = ReadField("Gốc", () => sub.Origin, new Point3d(double.NaN, double.NaN, 0));
        double x = origin.X - center.X, y = origin.Y - center.Y;
        if (Math.Abs(origin.Z - center.Z) > 1e-6) errors.Add("Gốc cấu kiện khác mặt phẳng Assembly.");
        var parent = ReadField("Cha", () => sub.SubassemblyHookTo, ObjectId.Null);
        string? parentKey = parent.IsNull ? null : ReadField("Định danh cha", () => parent.Handle.ToString(), "?");
        int? hook = parent.IsNull ? null : ReadField("Chỉ số móc", () => sub.PointIndexHookTo, -1);
        int side = ReadField("Phía", () => sub.Side switch
        {
            CD.SubassemblySideType.Left => -1, CD.SubassemblySideType.Right => 1, _ => 0
        }, 0);
        bool sac = ReadField("SAC", () => sub.IsFromSubassemblyComposer, false);
        string status = sac ? ReadField("Trạng thái", () => sub.Status.ToString(), "Không rõ") : "Không áp dụng";
        bool? embedded = sac ? ReadField<bool?>("Nhúng", () => sub.UseEmbeddedProject, null) : null;
        var parameters = new Dictionary<string, double>(StringComparer.Ordinal);
        try
        {
            foreach (CR.ParamDouble item in sub.ParamsDouble) parameters.Add(item.Key, item.Value);
            foreach (CR.ParamLong item in sub.ParamsLong) parameters.Add(item.Key, item.Value);
        }
        catch (Exception ex) { errors.Add("Tham số số học: " + ex.Message); }
        var points = ReadField("Điểm", () => sub.Points.Cast<CD.Point>().Select(pt =>
            new AssemblyPoint(pt.Index, x + pt.Offset, y + pt.Elevation, pt.Codes.Cast<string>().ToArray())).ToArray(), []);
        var links = ReadField("Link", () => sub.Links.Cast<CD.Link>().Select(link => new AssemblyLink(link.Index,
            link.Points.Cast<CD.Point>().Select(p => p.Index).ToArray(), link.Codes.Cast<string>().ToArray())).ToArray(), []);
        var shapes = ReadField("Shape", () => sub.Shapes.Cast<CD.Shape>().Select(shape => new AssemblyShape(shape.Index,
            shape.Links.Cast<CD.Link>().Select(l => l.Index).ToArray(), shape.Codes.Cast<string>().ToArray())).ToArray(), []);
        return new(key, name, group, side, parentKey, hook, x, y, points, links, shapes, parameters, sac, status, embedded,
            errors.Count > 0 ? string.Join("; ", errors) : null, offset);
    }
}
