// (C) Copyright 2026 by T27
// MCP Bridge — Tạo bảng AutoCAD gốc (AcDbTable) qua POST /table (không sinh Text rỗng, hỗ trợ công thức)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object CreateNativeTable(Document doc, string body)
        {
            Database db = doc.Database;
            using JsonDocument jd = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            JsonElement root = jd.RootElement;

            string title = GetStr(root, "title", "");
            List<string> headers = ReadStringList(root, "headers");
            List<List<string>> rows = ReadStringMatrix(root, "rows");
            List<double> colWidths = ReadDoubleList(root, "col_widths");
            double rawRowH = GetDbl(root, "row_height", 3.5);
            double rawTxtH = GetDbl(root, "text_height", 1.4);
            string layer = GetStr(root, "layer", "BANG_THONG_KE");
            Point3d ins = GetPt3d(root, "insert_point", Point3d.Origin);
            bool zoomToTable = GetBool(root, "zoom_to_table", false);
            CellAlignment dataAlign = ParseCellAlignment(GetStr(root, "data_alignment", "middle_center"));

            McpTableSpecValidationResult spec = McpBridgeContractCore.ValidateTableRequestSpec(
                title, headers, rows.Cast<IReadOnlyList<string>>().ToList(), colWidths, rawRowH, rawTxtH);
            if (!spec.Ok)
                throw new ArgumentException(spec.ErrorMessage ?? "Thông số bảng không hợp lệ.");

            int formulaCells = 0;
            var formulaErrors = new List<string>();
            string handle;
            Extents3d ext;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (!lt.Has(layer))
                {
                    lt.UpgradeOpen();
                    EnsureLayerInTr(tr, db, lt, layer, 7);
                }
                ObjectId styleId = EnsureTahomaTextStyle(tr, db);

                var tb = new ATable();
                tb.SetDatabaseDefaults(db);
                if (!db.Tablestyle.IsNull) tb.TableStyle = db.Tablestyle;
                tb.Position = ins;
                tb.SetSize(spec.RowCount, spec.ColumnCount);
                tb.Layer = layer;

                tb.SuppressRegenerateTable(true);
                try
                {
                    for (int c = 0; c < spec.ColumnCount; c++)
                        tb.Columns[c].Width = spec.ColumnWidths[c];

                    PopulateNativeTableCells(tb, spec, title, headers, rows, styleId, dataAlign, ref formulaCells, formulaErrors);
                }
                finally
                {
                    tb.SuppressRegenerateTable(false);
                }

                tb.GenerateLayout();
                ms.AppendEntity(tb);
                tr.AddNewlyCreatedDBObject(tb, true);
                try { tb.RecomputeTableBlock(true); } catch { }

                handle = tb.Handle.ToString();
                ext = SafeGet(() => tb.GeometricExtents,
                    new Extents3d(new Point3d(ins.X, ins.Y - tb.Height, 0), new Point3d(ins.X + tb.Width, ins.Y, 0)));
                tr.Commit();
            }

            if (zoomToTable)
                ZoomToTableExtentsSafe(doc, ext);

            return new Dictionary<string, object?>
            {
                ["status"] = "success",
                ["engine"] = $"C# .NET AcDbTable (PID {Environment.ProcessId})",
                ["document"] = doc.Name,
                ["handle"] = handle,
                ["rows"] = spec.RowCount,
                ["columns"] = spec.ColumnCount,
                ["formula_cells"] = formulaCells,
                ["formula_errors"] = formulaErrors,
                ["bounding_box"] = new[] { R4(ext.MinPoint.X), R4(ext.MinPoint.Y), R4(ext.MaxPoint.X), R4(ext.MaxPoint.Y) },
                ["width"] = R4(ext.MaxPoint.X - ext.MinPoint.X),
                ["height"] = R4(ext.MaxPoint.Y - ext.MinPoint.Y),
            };
        }

        private static void PopulateNativeTableCells(
            ATable tb, McpTableSpecValidationResult spec, string title, List<string> headers, List<List<string>> rows,
            ObjectId styleId, CellAlignment dataAlign, ref int formulaCells, List<string> formulaErrors)
        {
            int r = 0;
            if (spec.HasTitle)
            {
                tb.Rows[r].Style = "_TITLE";
                tb.Rows[r].Height = spec.RowHeight * 1.35;
                if (spec.ColumnCount > 1) tb.MergeCells(CellRange.Create(tb, r, 0, r, spec.ColumnCount - 1));
                SetNativeCell(tb, r, 0, title, spec.TextHeight * 1.25, styleId, CellAlignment.MiddleCenter, ref formulaCells, formulaErrors);
                r++;
            }
            if (spec.HasHeader)
            {
                tb.Rows[r].Style = "_HEADER";
                tb.Rows[r].Height = spec.RowHeight * 1.15;
                for (int c = 0; c < spec.ColumnCount; c++)
                {
                    string h = c < headers.Count ? headers[c] : "";
                    SetNativeCell(tb, r, c, h, spec.TextHeight, styleId, CellAlignment.MiddleCenter, ref formulaCells, formulaErrors);
                }
                r++;
            }
            foreach (List<string> row in rows)
            {
                tb.Rows[r].Style = "_DATA";
                tb.Rows[r].Height = spec.RowHeight;
                for (int c = 0; c < spec.ColumnCount; c++)
                {
                    string v = c < row.Count ? row[c] : "";
                    SetNativeCell(tb, r, c, v, spec.TextHeight * 0.92, styleId, dataAlign, ref formulaCells, formulaErrors);
                }
                r++;
            }
        }

        private static void ZoomToTableExtentsSafe(Document doc, Extents3d ext)
        {
            try
            {
                double padX = (ext.MaxPoint.X - ext.MinPoint.X) * 0.05;
                double padY = (ext.MaxPoint.Y - ext.MinPoint.Y) * 0.05;
                string p1 = string.Format(CultureInfo.InvariantCulture, "{0},{1}", ext.MinPoint.X - padX, ext.MinPoint.Y - padY);
                string p2 = string.Format(CultureInfo.InvariantCulture, "{0},{1}", ext.MaxPoint.X + padX, ext.MaxPoint.Y + padY);
                doc.SendStringToExecute($"._ZOOM _W {p1} {p2}\n", true, false, false);
                PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        private static void SetNativeCell(ATable tb, int row, int col, string text, double height, ObjectId styleId,
            CellAlignment align, ref int formulaCells, List<string> formulaErrors)
        {
            Cell cell = tb.Cells[row, col];
            cell.TextStyleId = styleId;
            cell.TextHeight = height;
            cell.Alignment = align;

            McpTableCellKind kind = McpBridgeContractCore.ClassifyTableCell(text);
            if (kind == McpTableCellKind.Blank) return;

            if (kind == McpTableCellKind.Formula)
            {
                try
                {
                    if (cell.Contents.Count == 0) cell.Contents.Add();
                    cell.Contents[0].Formula = text;
                    formulaCells++;
                    return;
                }
                catch (System.Exception ex)
                {
                    formulaErrors.Add($"R{row + 1}C{col + 1} '{text}': {ex.Message}");
                }
            }
            cell.TextString = text;
        }

        private static CellAlignment ParseCellAlignment(string s)
        {
            switch ((s ?? "").Trim().ToLowerInvariant())
            {
                case "left":
                case "middle_left":
                    return CellAlignment.MiddleLeft;
                case "right":
                case "middle_right":
                    return CellAlignment.MiddleRight;
                default:
                    return CellAlignment.MiddleCenter;
            }
        }
    }
}
