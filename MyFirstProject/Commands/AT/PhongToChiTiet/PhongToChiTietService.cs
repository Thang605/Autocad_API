using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.PhongToChiTiet;

internal static class PhongToChiTietService
{
    public static int Execute(Database db, Editor ed, PhongToChiTietOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var origin = o.Points[0];
        var destination = o.Points[1];
        SamePlane(origin, destination);
        if (destination.DistanceTo(origin) <= Eps) throw new ArgumentException("Hãy đặt bản phóng cách điểm gốc.");
        double ratio = PresentationRatio(o.SourceScale, o.Scale);
        var matrix = Matrix3d.Displacement(destination - origin) * Matrix3d.Scaling(o.Zoom, origin);
        foreach (var id in o.Sources)
        {
            var src = d.Source<Entity>(id);
            var bounds = src.GeometricExtents;
            if (!InPlane(origin.Z, bounds.MinPoint.Z, bounds.MaxPoint.Z))
                throw new ArgumentException($"Đối tượng {src.Handle} không nằm trong mặt phẳng XY qua điểm gốc.");
            if (src is Dimension and not (AlignedDimension or RotatedDimension or ArcDimension or RadialDimension or DiametricDimension))
                throw new ArgumentException("Chỉ hỗ trợ Dim thẳng, cung, bán kính hoặc đường kính.");
            if (src.Annotative == AnnotativeStates.True)
                throw new ArgumentException("Không phóng đối tượng Annotative. Hãy chọn đối tượng 2D thường.");
            using var copy = (Entity)src.Clone();
            if (copy is Hatch hatch) hatch.Associative = false;
            copy.TransformBy(matrix);
            switch (copy)
            {
                case Dimension dim:
                    dim.Dimlfac = DetailFactor(((Dimension)src).Dimlfac, o.Zoom);
                    dim.Dimscale = d.K;
                    dim.Dimtxt = 2;
                    dim.Dimasz = 1.8;
                    break;
                case DBText text:
                    text.Height = ((DBText)src).Height * ratio;
                    break;
                case MText note:
                    note.TextHeight = ((MText)src).TextHeight * ratio;
                    break;
                case MLeader leader:
                    leader.Scale = d.K;
                    leader.TextHeight = 2;
                    leader.ArrowSize = 1.8;
                    break;
                case Hatch pattern when !pattern.IsSolidFill:
                    pattern.PatternScale = ((Hatch)src).PatternScale * ratio;
                    break;
                case Curve curve:
                    curve.LinetypeScale = src.LinetypeScale * ratio;
                    break;
            }
            d.Add(copy, preserve: true);
            if (copy is DBText label) label.AdjustAlignment(db);
        }
    });
}
