using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Autodesk.Civil.Settings;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using CD = Autodesk.Civil.DatabaseServices;
using P = MyFirstProject.Shared.Civil.Catalogs.RoadPackageProfile;

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

public static class TaoMatCatDienHinhService
{
    public static (List<NamedObjectItem> Assemblies, List<NamedObjectItem> Codes) Styles(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var styles = CivilDocument.GetCivilDocument(db).Styles;
        List<NamedObjectItem> Read(IEnumerable<ObjectId> ids) => ids.Where(id => PersistentState.IsAlive(id, db))
            .Select(id => new NamedObjectItem(((StyleBase)tr.GetObject(id, OpenMode.ForRead)).Name, id))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var result = (Read(styles.AssemblyStyles.Cast<ObjectId>()), Read(styles.CodeSetStyles.Cast<ObjectId>()));
        tr.Commit();
        return result;
    }

    /// <summary>Giao dịch thuộc bên gọi. Nếu gặp lỗi phải bỏ giao dịch, không commit một phần.</summary>
    public static ObjectId Create(Database db, Transaction tr, TaoMatCatDienHinhOptions options)
    {
        options.Validate();
        var civil = CivilDocument.GetCivilDocument(db);
        ValidateDrawing(db, tr, civil, options);
        // Mở lại cả ba sau khi xem trước; giữ cùng tệp bị khóa ghi qua cả hai lượt nạp.
        using var lane = P.Open(options.LanePath, P.Lane, options.Confirmed);
        using var shoulder = P.Open(options.ShoulderPath, P.Shoulder, options.Confirmed);
        using var slope = P.Open(options.SlopePath, P.Slope, options.Confirmed);
        var id = civil.AssemblyCollection.Add(options.Name, CD.AssemblyType.UndividedCrownedRoad, options.Location,
            options.AssemblyStyleId, options.CodeSetStyleId);
        var assembly = (CD.Assembly)tr.GetObject(id, OpenMode.ForWrite);
        assembly.Description = "Mặt cắt sơ bộ • PKT nhúng • chưa gán địa hình tự nhiên";
        P[] packages = [lane, shoulder, slope];
        AddSide(civil, tr, assembly, packages, -1, options.Left, options.LeftLayers);
        AddSide(civil, tr, assembly, packages, 1, options.Right, options.RightLayers);
        if (assembly.Name != options.Name || assembly.Type != CD.AssemblyType.UndividedCrownedRoad ||
            assembly.StyleId != options.AssemblyStyleId || assembly.CodeSetStyleId != options.CodeSetStyleId ||
            !(assembly.Location.DistanceTo(options.Location) <= P.Tolerance))
            throw new InvalidOperationException("Tên, kiểu, điểm đặt hoặc style Assembly không đúng sau khi dựng.");
        Verify(AssemblyReader.Read(db, tr, id), options);
        return id;
    }

    private static void ValidateDrawing(Database db, Transaction tr, CivilDocument civil, TaoMatCatDienHinhOptions o)
    {
        if (db.Insunits != UnitsValue.Meters || civil.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits != DrawingUnitType.Meters)
            throw new InvalidOperationException("Cần cả INSUNITS và Drawing Units của Civil ở mét. Lệnh không đổi đơn vị.");
        if (!PersistentState.IsAlive(o.AssemblyStyleId, db) || !PersistentState.IsAlive(o.CodeSetStyleId, db) ||
            !civil.Styles.AssemblyStyles.Cast<ObjectId>().Contains(o.AssemblyStyleId) ||
            !civil.Styles.CodeSetStyles.Cast<ObjectId>().Contains(o.CodeSetStyleId))
            throw new InvalidOperationException("Chọn lại Assembly Style và Code Set Style trong bản vẽ này.");
        foreach (ObjectId id in civil.AssemblyCollection)
            if (tr.GetObject(id, OpenMode.ForRead) is CD.Assembly existing &&
                string.Equals(existing.Name, o.Name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Đã có Assembly: " + o.Name);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string role in new[] { P.Lane, P.Shoulder, P.Slope })
            foreach (int sign in new[] { -1, 1 }) names.Add(PartName(o.Name, role, sign));
        foreach (ObjectId id in civil.SubassemblyCollection)
            if (tr.GetObject(id, OpenMode.ForRead) is CD.Subassembly sub && names.Contains(sub.Name))
                throw new InvalidOperationException("Đã có cấu kiện: " + sub.Name);
    }

    private static string PartName(string name, string role, int sign) => $"{name}_{role}_{(sign < 0 ? "Trai" : "Phai")}";

    private static void AddSide(CivilDocument civil, Transaction tr, CD.Assembly assembly, P[] packages,
        int sign, AssemblySideSpec spec, double[] layers)
    {
        var side = sign < 0 ? CD.SubassemblySideType.Left : CD.SubassemblySideType.Right;
        var expectedOrigin = assembly.Location;
        ObjectId parent = ObjectId.Null;
        CD.Point? hook = null;
        foreach (var package in packages)
        {
            var name = PartName(assembly.Name, package.Role, sign);
            var id = civil.SubassemblyCollection.ImportSACSubassembly(name, package.OriginalPath, assembly.Location);
            var part = (CD.Subassembly)tr.GetObject(id, OpenMode.ForWrite);
            part.UseEmbeddedProject = true;
            if (part.Side != side) part.Side = side;
            Configure(part, package.Role, spec, layers);
            part.Run();
            if (hook == null) assembly.AddSubassembly(id);
            else assembly.AddSubassembly(id, hook);
            part.Run();
            if (!part.HasParentAssembly || part.AssemblyId != assembly.ObjectId || part.SubassemblyHookTo != parent ||
                (!parent.IsNull && part.PointIndexHookTo != 1) || part.Side != side || !part.IsFromSubassemblyComposer ||
                !part.UseEmbeddedProject || part.Status != CD.SubassemblyStatus.UpToDate ||
                !(part.Origin.DistanceTo(expectedOrigin) <= P.Tolerance))
                throw new InvalidOperationException($"{name}: sai trạng thái PKT, phía, vị trí hoặc quan hệ cha–con.");
            if (package.Role == P.Slope) continue; // Hình đắp được đo lại bởi AssemblyAudit, không lấy làm điểm móc.
            var edges = part.Points.Cast<CD.Point>().Where(p => p.Index == 1).ToArray();
            if (edges.Length != 1) throw new InvalidOperationException($"{name}: thiếu hoặc trùng P1.");
            hook = edges[0];
            var (width, crossfall) = package.Role == P.Lane
                ? (spec.LaneWidth, spec.LaneSlope) : (spec.ShoulderWidth, spec.ShoulderSlope);
            P.CheckEdge(package.Role, sign, width, crossfall, hook.Index, hook.Codes.Cast<string>(), hook.Offset, hook.Elevation);
            parent = id;
            expectedOrigin = part.Origin + new Vector3d(hook.Offset, hook.Elevation, 0);
        }
    }

    private static void Configure(CD.Subassembly part, string role, AssemblySideSpec spec, double[] layers)
    {
        var d = part.ParamsDouble;
        switch (role)
        {
            case P.Lane:
                d["B_MD"].Value = spec.LaneWidth;
                d["B_ViaHe"].Value = 0;
                d["DocMatDuong"].Value = spec.LaneSlope;
                part.ParamsLong["N1"].Value = layers.Length;
                for (int i = 1; i <= layers.Length; i++)
                {
                    d[$"H{i}"].Value = layers[i - 1];
                    if (i > 1) d[$"B{i}_MR"].Value = 0;
                }
                break;
            case P.Shoulder:
                d["B_Le"].Value = spec.ShoulderWidth;
                d["I_Le"].Value = spec.ShoulderSlope;
                break;
            case P.Slope:
                d["DocTaluyDap"].Value = spec.FillSlope;
                d["DocTaluyDao"].Value = spec.CutSlope;
                break;
            default: throw new InvalidOperationException("Không có ánh xạ thông số: " + role);
        }
    }

    private static void Verify(AssemblySnapshot snapshot, TaoMatCatDienHinhOptions options)
    {
        var reports = AssemblyAudit.Check(snapshot, new AssemblyRequirements(options.Left, options.Right), P.Tolerance);
        var issues = reports.Where(f => f.Level != AssemblyLevel.Info).ToArray();
        if (issues.Length > 0)
            throw new InvalidOperationException("Không lưu mặt cắt: " + string.Join("; ", issues.Take(5).Select(f => $"{f.Key} {f.Message}")));
        if (snapshot.GroupCount != 2 || snapshot.Parts.Length != 6 || snapshot.Parts.Any(p => p.Embedded != true) ||
            reports.Count(f => f.Code == "ShapeArea") != options.LeftLayers.Length + options.RightLayers.Length)
            throw new InvalidOperationException("Sai số nhóm, cấu kiện nhúng hoặc vùng kín của các lớp.");
        foreach (int sign in new[] { -1, 1 })
        {
            var lane = snapshot.Parts.Single(p => p.Side == sign && p.ParentKey == null);
            var layers = sign < 0 ? options.LeftLayers : options.RightLayers;
            if (lane.Shapes.Length != layers.Length) throw new InvalidOperationException($"{lane.Name}: sai số lớp.");
            for (int i = 1; i <= layers.Length; ++i)
                if (!lane.Parameters.TryGetValue($"H{i}", out double h) || !(Math.Abs(h - layers[i - 1]) <= P.Tolerance) ||
                    (i > 1 && (!lane.Parameters.TryGetValue($"B{i}_MR", out double widening) || widening != 0)))
                    throw new InvalidOperationException($"{lane.Name}: sai chiều dày hoặc mở rộng lớp {i}.");
        }
    }
}
