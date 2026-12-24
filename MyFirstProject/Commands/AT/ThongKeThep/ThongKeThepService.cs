using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.Cad.Rebar2D;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

namespace MyFirstProject.Commands.AT.ThongKeThep;

internal static class ThongKeThepService
{
    public static (Bar[] Rows, int Views, int Groups, int Ignored) Scan(Database db, ObjectId[] sources)
    {
        var sets = new List<BarSet>();
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var id in sources)
        {
            if (!id.IsValid || id.IsErased || id.Database != db || tr.GetObject(id, OpenMode.ForRead) is not BlockReference block ||
                block.OwnerId != db.CurrentSpaceId) throw new ArgumentException("Dữ liệu đã thay đổi. Hãy chọn lại block.");
            if (RebarDrawing.Read(tr, block) is not BarSet set) continue;
            var scale = block.ScaleFactors;
            if (Math.Abs(Math.Abs(scale.X) - 1) > 1e-8 || Math.Abs(Math.Abs(scale.Y) - 1) > 1e-8)
                throw new ArgumentException($"Block {block.Handle} đã đổi tỷ lệ. Cần kiểm tra lại trước khi thống kê.");
            sets.Add(set);
        }
        tr.Commit();
        if (sets.Count == 0) throw new ArgumentException("Không tìm thấy block từ AT_Bo_Tri_Thep_2D hoặc AT_Rai_Thep_2D.");
        return (Schedule.Collect(sets), sets.Count, sets.Select(s => s.Id).Distinct().Count(), sources.Length - sets.Count);
    }

    public static void Execute(Database db, Editor ed, ThongKeThepOptions o)
    {
        var data = Scan(db, o.Sources);
        var rows = Schedule.TableRows(data.Rows, o.ByDiameter);
        using var tr = db.TransactionManager.StartTransaction();
        var d = new RebarDrawing(db, tr, o.Units);
        using var table = new ATable();
        table.SetDatabaseDefaults(db);
        table.TableStyle = db.Tablestyle;
        table.Position = o.Position;
        table.SetSize(rows.Count, rows[1].Length);
        table.SuppressRegenerateTable(true);
        try { Fill(table, d, rows); }
        finally { table.SuppressRegenerateTable(false); }
        table.GenerateLayout();
        d.Add(table, "15_KHUNG_BANG");
        tr.Commit();
        ed.WriteMessage($"\n{data.Views} hình, {data.Groups} bộ; bỏ qua {data.Ignored} block. Tổng thép: {data.Rows.Sum(x => x.WeightKg):N2} kg.");
    }

    private static void Fill(ATable table, RebarDrawing d, IReadOnlyList<string[]> rows)
    {
        double h = d.Units.TextHeight;
        int cols = rows[1].Length;
        table.MergeCells(CellRange.Create(table, 0, 0, 0, cols - 1));
        for (int r = 0; r < rows.Count; r++)
        {
            table.Rows[r].Style = r == 0 ? "_TITLE" : r == 1 ? "_HEADER" : "_DATA";
            for (int c = 0; c < rows[r].Length; c++)
            {
                var cell = table.Cells[r, c];
                cell.TextStyleId = d.Standard;
                cell.TextHeight = r == 0 ? 1.75 * h : h;
                cell.Alignment = CellAlignment.MiddleCenter;
                cell.Borders.Top.Margin = cell.Borders.Bottom.Margin = 0.35 * h;
                cell.Borders.Left.Margin = cell.Borders.Right.Margin = 0.45 * h;
                cell.TextString = rows[r][c];
            }
        }
        for (int c = 0; c < cols; c++)
            table.Columns[c].Width = (2 + Math.Max(5, rows.Skip(1).Max(row => row[c].Length))) * h;
        for (int r = 0; r < rows.Count; r++) table.Rows[r].Height = (r == 0 ? 3.5 : 2.5) * h;
    }
}
