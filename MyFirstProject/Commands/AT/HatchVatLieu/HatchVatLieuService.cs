using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

namespace MyFirstProject.Commands.AT.HatchVatLieu;

internal static class HatchVatLieuService
{
    public static int Execute(Database db, Editor ed, HatchVatLieuOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var boundaries = o.Sources.Select(d.Path).ToArray();
        if (boundaries.Any(c => !c.Closed || c.Area <= 1e-12))
            throw new ArgumentException("Biên phải kín, có diện tích dương.");
        if (o.Material == 0)
        {
            if (boundaries.Length != 2) throw new ArgumentException("BTCT cần hai biên kín. Vui lòng chọn lại.");
            var outer = boundaries[0];
            var core = boundaries[1];
            if (outer.Area < core.Area) (outer, core) = (core, outer);
            CheckCore(outer, core);
            Fill(db, d, o, outer, core);
            return;
        }
        foreach (var outer in boundaries) Fill(db, d, o, outer, null);
    });

    // Kiểm tra trên Region tạm; không sửa hay xóa đường bao gốc.
    private static void CheckCore(Curve outer, Curve core)
    {
        QuickDraft.SamePlane(outer.StartPoint, core.StartPoint);
        using var hits = new Point3dCollection();
        outer.IntersectWith(core, Intersect.OnBothOperands, hits, IntPtr.Zero, IntPtr.Zero);
        if (hits.Count != 0 || outer.Area <= core.Area)
            throw new ArgumentException("Đai phải nằm hẳn trong biên ngoài, không giao hoặc chạm biên.");
        using var shell = RegionFrom(outer);
        using var hole = RegionFrom(core);
        double expected = shell.Area - hole.Area;
        shell.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
        if (Math.Abs(shell.Area - expected) > Math.Max(1e-12, core.Area * 1e-6))
            throw new ArgumentException("Không xác định được lõi đai nằm trong mặt cắt.");
    }

    private static AcadRegion RegionFrom(Curve curve)
    {
        using var clone = (Curve)curve.Clone();
        using var input = new DBObjectCollection { clone };
        using var regions = AcadRegion.CreateFromCurves(input);
        if (regions.Count == 1) return (AcadRegion)regions[0];
        foreach (DBObject obj in regions) obj.Dispose();
        throw new ArgumentException("Đường bao không tạo thành một vùng duy nhất.");
    }

    private static void Fill(Database db, QuickDraft d, HatchVatLieuOptions o, Curve outer, Curve? core)
    {
        string pattern = o.Material switch { 2 => "EARTH", 3 => "GRAVEL", _ => "AR-CONC" };
        using var hatch = new Hatch();
        hatch.SetDatabaseDefaults(db);
        d.Add(hatch);
        hatch.Normal = Vector3d.ZAxis;
        hatch.Elevation = outer.StartPoint.Z;
        hatch.HatchStyle = HatchStyle.Normal;
        hatch.SetHatchPattern(HatchPatternType.PreDefined, pattern);
        hatch.PatternScale = (o.Material <= 1 ? .2 : 1) * d.K * o.Factor;
        hatch.PatternAngle = o.Degrees * Math.PI / 180;
        hatch.SetHatchPattern(HatchPatternType.PreDefined, pattern);
        hatch.Associative = true;
        using var loop = new ObjectIdCollection { outer.ObjectId };
        hatch.AppendLoop(HatchLoopTypes.Outermost, loop);
        if (core != null)
        {
            using var inner = new ObjectIdCollection { core.ObjectId };
            hatch.AppendLoop(HatchLoopTypes.Default, inner);
        }
        hatch.EvaluateHatch(true);
    }
}
