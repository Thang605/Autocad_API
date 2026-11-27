using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.Settings;
using MyFirstProject.Shared.Civil.Catalogs;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;
using CivilSubassembly = Autodesk.Civil.DatabaseServices.Subassembly;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

internal static partial class ThuVienSubassemblyService
{
    public static void ValidateDrawing(Database db)
    {
        if (Application.DocumentManager.MdiActiveDocument?.Database != db)
            throw new InvalidOperationException("Bản vẽ hiện hành đã thay đổi. Hãy mở lại lệnh.");
        if (typeof(CivilDocument).Assembly.GetName().Version?.Major != 13 ||
            typeof(CivilDocument).Assembly.GetName().Version?.Minor != 9)
            throw new InvalidOperationException("Luồng nhập này chỉ xác minh cho Civil 3D 2027 (AeccDbMgd 13.9).");
        var civil = CivilDocument.GetCivilDocument(db);
        if (db.Insunits != UnitsValue.Meters || civil.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits != DrawingUnitType.Meters)
            throw new InvalidOperationException("Cần cả INSUNITS và Drawing Settings của Civil ở Meters. Không tự thay đổi đơn vị bản vẽ.");
    }

    public static Point3d GetAssemblyLocation(Database db, ObjectId id)
    {
        if (!PersistentState.IsAlive(id, db)) throw new InvalidOperationException("Hãy chọn Assembly hiện có.");
        using var tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(id, OpenMode.ForRead) is not CivilAssembly assembly)
            throw new InvalidOperationException("Đối tượng đích phải là Assembly, không phải Corridor.");
        var point = assembly.Location;
        tr.Commit();
        return point;
    }

    public static string Import(Database db, ValidatedCatalogPackage package, string name, Point3d location, ObjectId assemblyId)
    {
        ValidateDrawing(db);
        name = name.Trim();
        if (name.Length == 0 || name.Length > 200) throw new InvalidOperationException("Tên phải dài 1–200 ký tự.");
        using var tr = db.TransactionManager.StartTransaction();
        var civil = CivilDocument.GetCivilDocument(db);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ObjectId id in civil.SubassemblyCollection)
            if (PersistentState.IsAlive(id, db) && tr.GetObject(id, OpenMode.ForRead) is CivilSubassembly sa) existing.Add(sa.Name);
        if (existing.Contains(name)) throw new InvalidOperationException("Tên Subassembly đã tồn tại. Nhập tên khác để tránh ghi đè.");
        CivilAssembly? target = null;
        if (!assemblyId.IsNull)
        {
            if (!PersistentState.IsAlive(assemblyId, db) || tr.GetObject(assemblyId, OpenMode.ForWrite) is not CivilAssembly a)
                throw new InvalidOperationException("Assembly đích không còn hợp lệ.");
            target = a;
            location = a.Location; // Root attachment, never confuse a Civil Point hook with a WCS Point3d.
        }
        // Public Civil API owns extraction and generator execution. Never change SECURELOAD/TRUSTEDPATHS.
        ObjectId created = civil.SubassemblyCollection.ImportSACSubassembly(name, package.OriginalPath, location);
        if (!PersistentState.IsAlive(created, db)) throw new InvalidOperationException("Civil không trả về Subassembly hợp lệ.");
        if (tr.GetObject(created, OpenMode.ForWrite) is not CivilSubassembly imported)
            throw new InvalidOperationException("Đối tượng nhập không phải Subassembly.");
        if (target != null)
        {
            target.AddSubassembly(created);
            if (imported.AssemblyId != assemblyId) throw new InvalidOperationException("Civil không ghép Subassembly vào Assembly đích.");
        }
        tr.Commit();
        return $"Đã tạo '{name}'" + (target == null ? " độc lập." : " tại gốc Assembly (nhóm mới).") +
            " Giữ tham số mặc định của PKT; chưa đặt target hoặc rebuild Corridor.";
    }
}
