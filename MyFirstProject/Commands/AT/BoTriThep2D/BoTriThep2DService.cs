using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.Cad.Rebar2D;

namespace MyFirstProject.Commands.AT.BoTriThep2D;

internal static class BoTriThep2DService
{
    public static void Execute(Database db, Editor ed, BoTriThep2DOptions o)
    {
        var s = o.Spec;
        var b = s.Layout(o.Name, o.Members);
        var set = new BarSet(Guid.NewGuid(), b.Bars);
        using var tr = db.TransactionManager.StartTransaction();
        var d = new RebarDrawing(db, tr, o.Units);
        d.View(o.Section, "NGANG", set, block => Draw(d, block, s, b, true));
        d.View(o.Elevation, "DOC", set, block => Draw(d, block, s, b, false));
        tr.Commit();
        ed.WriteMessage($"\n{o.Name} × {o.Members}: {b.Bars.Sum(x => x.WeightKg):N2} kg. Chọn một hoặc cả hai block bằng AT_Thong_Ke_Thep.");
    }

    private static void Draw(RebarDrawing d, BlockTableRecord block, BeamSpec s, BeamLayout b, bool cross)
    {
        double w = cross ? s.Width : s.Length, h = s.Height, t = b.StirrupOffset;
        double text = 2 * d.Units.Scale;
        var bars = b.Bars;
        d.Rectangle(block, "04_BAO_BT", w, h);
        if (cross) d.Rectangle(block, "05_BAO_COT_THEP", w, h, t);
        else
            for (int i = 0; i < b.Stirrups.Count; i++)
            {
                double x = t + b.Stirrups.At(i);
                d.Path(block, "05_BAO_COT_THEP", false, (x, t), (x, h - t));
            }
        void Callout(int index, double x, double y, double labelY, string note)
        {
            d.Path(block, "03_DIM", false, (x, y), (w + text, labelY), (w + 2 * text, labelY));
            d.Text(block, w + 2.4 * text, labelY - text * 0.4, $"({bars[index].Mark}) {note}");
        }
        void MainBars(int index, BarRow row, double y, double labelY)
        {
            var bar = bars[index];
            if (cross)
                for (int i = 0; i < bar.Count; i++) d.Dot(block, row.Offset + row.Along.At(i), y, bar.Diameter);
            else d.Path(block, "06_THEP", false, (s.Cover, y), (w - s.Cover, y));
            Callout(index, w - (cross ? row.Offset : s.Cover), y, labelY, $"{bar.Count}%%c{bar.Diameter}  L={bar.LengthMm:0.##}");
        }
        double delta = Math.Max(h / 2 - 0.5 * text, text * 2);
        MainBars(0, b.Top, h - b.Top.Offset, h / 2 + delta);
        MainBars(1, b.Bottom, b.Bottom.Offset, h / 2 - delta);
        Callout(2, w - t, h / 2, h / 2, $"{bars[2].Count}%%c{s.TieDia} a{b.Stirrups.Pitch:0.##}  L={bars[2].LengthMm:0.##}");
        string title = cross ? "MẶT CẮT NGANG" : "MẶT CẮT DỌC";
        d.Text(block, 0, Math.Max(h, h / 2 + delta) + 1.6 * text, $"{title}  {bars[0].Member}", true);
        d.Text(block, 0, Math.Min(0, h / 2 - delta) - 2.2 * text,
            $"{w:0} x {h:0} mm    c={s.Cover}    SL: {bars[0].Members}");
    }
}
