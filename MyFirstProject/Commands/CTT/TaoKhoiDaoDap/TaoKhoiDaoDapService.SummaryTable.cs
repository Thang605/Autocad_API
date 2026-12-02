using System;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        private static ObjectId InsertVolumeSummaryTable(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            LayerTable layerTable,
            Point3d insertPoint,
            TaoKhoiDaoDapOptions options,
            CutFillExecutionResult res)
        {
            const string tableLayer = "15_KHUNG_BANG";
            ObjectId layerId = layerTable.Has(tableLayer) ? layerTable[tableLayer] : db.Clayer;

            var tbl = new ATable();
            tbl.SetDatabaseDefaults(db);
            tbl.LayerId = layerId;
            tbl.Position = insertPoint;

            tbl.SuppressRegenerateTable(true);
            try
            {
                tbl.SetSize(6, 6);
                tbl.SetRowHeight(7.0);
                tbl.Rows[0].Height = 10.0;
                tbl.Rows[1].Height = 8.0;

                double[] colWidths = { 42.0, 20.0, 26.0, 34.0, 42.0, 42.0 };
                for (int c = 0; c < colWidths.Length; c++)
                {
                    tbl.Columns[c].Width = colWidths[c];
                }

                var textStyleTable = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                if (textStyleTable.Has("Standard"))
                {
                    tbl.Cells.TextStyleId = textStyleTable["Standard"];
                }

                tbl.Cells[0, 0].TextString =
                    $"BẢNG THỐNG KÊ KHỐI LƯỢNG 3D SOLID ĐÀO / ĐẮP ({options.BaseSurfaceName} vs {options.ComparisonSurfaceName})";
                tbl.MergeCells(CellRange.Create(tbl, 0, 0, 0, 5));
                tbl.Cells[0, 0].Alignment = CellAlignment.MiddleCenter;
                tbl.Cells[0, 0].TextHeight = 3.2;

                string[] headers =
                {
                    "Hạng mục",
                    "Số vùng",
                    "Số khối Solid",
                    "Diện tích 2D (m²)",
                    "Thể tích giải tích (m³)",
                    "Thể tích 3D Solid (m³)"
                };

                for (int c = 0; c < headers.Length; c++)
                {
                    tbl.Cells[1, c].TextString = headers[c];
                    tbl.Cells[1, c].Alignment = CellAlignment.MiddleCenter;
                    tbl.Cells[1, c].TextHeight = 2.4;
                }

                SetRowValues(tbl, 2, "Đào (Cut)",
                    res.CutZoneCount.ToString(),
                    res.CreatedCutSolidIds.Count.ToString(),
                    res.CutArea.ToString("N2"),
                    res.AnalyticalCutVolume.ToString("N3"),
                    res.ActualSolidCutVolume.ToString("N3"));

                SetRowValues(tbl, 3, "Đắp (Fill)",
                    res.FillZoneCount.ToString(),
                    res.CreatedFillSolidIds.Count.ToString(),
                    res.FillArea.ToString("N2"),
                    res.AnalyticalFillVolume.ToString("N3"),
                    res.ActualSolidFillVolume.ToString("N3"));

                double netAnalytical = res.AnalyticalFillVolume - res.AnalyticalCutVolume;
                double netSolid = res.ActualSolidFillVolume - res.ActualSolidCutVolume;
                SetRowValues(tbl, 4, "Chênh lệch (Đắp - Đào)",
                    (res.CutZoneCount + res.FillZoneCount).ToString(),
                    (res.CreatedCutSolidIds.Count + res.CreatedFillSolidIds.Count).ToString(),
                    (res.CutArea + res.FillArea).ToString("N2"),
                    netAnalytical.ToString("+#,##0.000;-#,##0.000;0.000"),
                    netSolid.ToString("+#,##0.000;-#,##0.000;0.000"));

                tbl.Cells[5, 0].TextString =
                    $"Ghi chú: Đắp = Mặt so sánh cao hơn Mặt gốc; Đào = Mặt gốc cao hơn Mặt so sánh. Sai số chiều dày lọc: {options.MinHeightTolerance:0.###} m.";
                tbl.MergeCells(CellRange.Create(tbl, 5, 0, 5, 5));
                tbl.Cells[5, 0].Alignment = CellAlignment.MiddleLeft;
                tbl.Cells[5, 0].TextHeight = 2.0;
            }
            finally
            {
                tbl.SuppressRegenerateTable(false);
            }

            tbl.GenerateLayout();
            ObjectId tableId = modelSpace.AppendEntity(tbl);
            tr.AddNewlyCreatedDBObject(tbl, true);
            return tableId;
        }

        private static void SetRowValues(ATable tbl, int row, string label, params string[] numericCols)
        {
            tbl.Cells[row, 0].TextString = label;
            tbl.Cells[row, 0].Alignment = CellAlignment.MiddleLeft;
            tbl.Cells[row, 0].TextHeight = 2.2;

            for (int i = 0; i < numericCols.Length; i++)
            {
                tbl.Cells[row, i + 1].TextString = numericCols[i];
                tbl.Cells[row, i + 1].Alignment = CellAlignment.MiddleRight;
                tbl.Cells[row, i + 1].TextHeight = 2.2;
            }
        }
    }
}
