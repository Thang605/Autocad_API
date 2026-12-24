using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;

namespace MyFirstProject.Commands.AT.RaiThep2D;

internal static class RaiThep2DService
{
    public static (Bar Bar, Distribution Dist) Measure(Database db, Transaction tr, RaiThep2DOptions o)
    {
        if (o.Source.IsNull || !o.Source.IsValid || o.Source.IsErased || o.Source.Database != db ||
            tr.GetObject(o.Source, OpenMode.ForRead) is not Curve c || c.OwnerId != db.CurrentSpaceId)
            throw new ArgumentException("Hãy chọn lại thanh mẫu trong không gian hiện hành.");
        var delta = o.Last - o.First;
        if (Math.Abs(delta.Z) > 1e-8) throw new ArgumentException("Hai tim biên phải có cùng cao độ Z.");
        double length = c switch
        {
            Line line when Math.Abs(line.Delta.Z) < 1e-8 => line.Length,
            Polyline poly when poly.Normal.IsParallelTo(Vector3d.ZAxis) => poly.Length,
            _ => throw new ArgumentException("Tim mẫu phải là Line hoặc Polyline trong mặt phẳng song song XY.")
        };
        if (length <= 0) throw new ArgumentException("Thanh mẫu có chiều dài bằng 0.");
        double span = delta.Length * o.Units.MmPerUnit;
        var dist = o.ByStep ? Distribution.ByStep(span, o.Step, o.Diameter) : Distribution.ByCount(span, o.Count, o.Diameter);
        var bar = new Bar(o.Name, o.Mark, "Mẫu", o.Diameter, dist.Count, o.Members, length * o.Units.MmPerUnit + o.Extra);
        bar.Validate();
        return (bar, dist);
    }

    public static void Execute(Database db, Editor ed, RaiThep2DOptions o)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var (bar, dist) = Measure(db, tr, o);
        var set = new BarSet(Guid.NewGuid(), [bar]);
        var d = new RebarDrawing(db, tr, o.Units);
        var dir = (o.Last - o.First).GetNormal();
        d.View(o.First, "RAI", set, block =>
        {
            for (int i = 0; i < dist.Count; ++i)
                d.Dot(block, dir.X * dist.At(i), dir.Y * dist.At(i), bar.Diameter);
            double h = o.Units.Scale * 2;
            double end = Math.Max(0, dir.X * dist.At(dist.Count - 1));
            double y = dir.X > 0 ? dir.Y * dist.At(dist.Count - 1) : 0;
            double offset = bar.Diameter / 2.0 + 1.5 * h;
            d.Path(block, "03_DIM", false, (end, y), (end + offset, y + offset), (end + offset + h, y + offset));
            d.Text(block, end + offset + 1.4 * h, y + offset - 0.4 * h,
                $"{bar.Member} ({bar.Mark})  {bar.Count}%%c{bar.Diameter} a{dist.Pitch:0.##}  L={bar.LengthMm:0.##}  SL: {bar.Members}");
        });
        tr.Commit();
        ed.WriteMessage($"\n{bar.Member} ({bar.Mark}): {bar.TotalCount} thanh, {bar.TotalM:N3} m, {bar.WeightKg:N2} kg. Chọn block dãy thép để thống kê.");
    }
}
