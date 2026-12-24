using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.OffsetLienTiep;

internal static class OffsetLienTiepService
{
    public static int Execute(Database db, Editor ed, OffsetLienTiepOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var source = d.Path(o.Sources.Single());
        var side = o.Points[0];
        SamePlane(source.StartPoint, side);
        var foot = source.GetClosestPointTo(side, false);
        var normal = Left(source.GetFirstDerivative(foot));
        double target = (side - foot).DotProduct(normal);
        if (Math.Abs(target) < Eps) throw new ArgumentException("Chọn điểm lệch hẳn về phía cần offset.");
        // AutoCAD quy ước dấu offset khác nhau giữa đường hở và đường tròn.
        // Xác nhận hướng bằng hình học của bước đầu, không dựa vào thứ tự các đỉnh.
        int sign = -Math.Sign(target);
        var distances = Offsets(o.Steps);
        foreach (double distance in distances)
        {
            bool initial = distance == distances[0];
            if (TryOffset(d, source, sign * distance, foot, normal, target, initial)) continue;
            if (initial && TryOffset(d, source, -sign * distance, foot, normal, target, true)) { sign *= -1; continue; }
            throw new ArgumentException($"Không thể offset tại {distance:G6} m về phía đã chọn. Không tạo bản sao nào.");
        }
    });

    private static bool TryOffset(QuickDraft draft, Curve source, double distance, Point3d foot,
        Vector3d normal, double target, bool verify)
    {
        DBObjectCollection curves;
        try { curves = source.GetOffsetCurves(distance); }
        catch (Autodesk.AutoCAD.Runtime.Exception ex) when (ex.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.InvalidInput)
        { return false; }
        using (curves)
        {
            try
            {
                if (curves.Count == 0) return false;
                if (verify)
                {
                    var nearest = curves.Cast<Curve>().Select(c => c.GetClosestPointTo(foot, false))
                        .MinBy(p => p.DistanceTo(foot));
                    if ((nearest - foot).DotProduct(normal) * target <= 0) return false;
                }
                foreach (Curve curve in curves) draft.Add(curve);
                return true;
            }
            finally { foreach (DBObject obj in curves) obj.Dispose(); }
        }
    }
}
