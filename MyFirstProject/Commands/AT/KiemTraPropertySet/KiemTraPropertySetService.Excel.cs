using System;
using System.Collections.Generic;
using System.Linq;

using ClosedXML.Excel;

using MyFirstProject.Commands.AT.KiemTraPropertySet.Core;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    internal static partial class KiemTraPropertySetService
    {
        public static void ExportToExcel(string filePath, CadPropertyCompareReport report)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));
            if (report == null) throw new ArgumentNullException(nameof(report));

            PropertyCompareResult result = report.Result;
            using var workbook = new XLWorkbook();
            workbook.Style.Font.FontName = "Segoe UI";
            workbook.Style.Font.FontSize = 10;

            WriteSummarySheet(workbook, report, result);
            WriteDetailsSheet(workbook, result);

            workbook.SaveAs(filePath);
        }

        private static void WriteSummarySheet(XLWorkbook workbook, CadPropertyCompareReport report, PropertyCompareResult result)
        {
            var ws = workbook.Worksheets.Add("TongHopNhom");
            ws.Cell(1, 1).Value = "BÁO CÁO KIỂM TRA PROPERTY SET ĐỐI TƯỢNG";
            ws.Range(1, 1, 1, 6).Merge().Style
                .Font.SetBold(true)
                .Font.SetFontSize(13)
                .Fill.SetBackgroundColor(XLColor.FromHtml("#D9E1F2"));

            string conclusion = result.TotalEvaluatedCount < 2
                ? "Chưa đủ đối tượng (>= 2) để kết luận đồng nhất"
                : (result.AllIdentical ? "ĐỒNG NHẤT — Các đối tượng có Property Set giống nhau" : "CÓ KHÁC BIỆT — Phát hiện nhiều nhóm Property Set khác nhau");

            ws.Cell(2, 1).Value = "Kết luận:";
            ws.Cell(2, 2).Value = conclusion;
            ws.Range(2, 2, 2, 6).Merge().Style.Font.SetBold(true);

            ws.Cell(3, 1).Value = "Tổng quét:";
            ws.Cell(3, 2).Value = result.TotalScannedCount;
            ws.Cell(3, 3).Value = "Đã kiểm tra:";
            ws.Cell(3, 4).Value = result.TotalEvaluatedCount;
            ws.Cell(3, 5).Value = "Số nhóm / Thời gian:";
            ws.Cell(3, 6).Value = $"{result.Groups.Count} nhóm ({report.ElapsedMilliseconds} ms)";

            string[] headers =
            {
                "STT",
                "Nhóm / Trạng thái",
                "Số lượng ĐT",
                "Tỷ lệ (%)",
                "Layer",
                "Tóm tắt Property Set / Khác biệt"
            };

            const int headerRow = 5;
            for (int c = 0; c < headers.Length; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = headers[c];
                cell.Style.Font.SetBold(true);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#4472C4"));
                cell.Style.Font.SetFontColor(XLColor.White);
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            int r = headerRow + 1;
            int totalEval = Math.Max(1, result.TotalEvaluatedCount);
            for (int i = 0; i < result.Groups.Count; i++)
            {
                var g = result.Groups[i];
                double pct = g.Entities.Count * 100.0 / totalEval;
                ws.Cell(r, 1).Value = i + 1;
                ws.Cell(r, 2).Value = g.GroupLabel;
                ws.Cell(r, 3).Value = g.Entities.Count;
                ws.Cell(r, 4).Value = Math.Round(pct, 1);
                ws.Cell(r, 5).Value = g.LayersSummary;
                ws.Cell(r, 6).Value = g.SummaryText;

                if (g.MatchesSample)
                    ws.Row(r).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#E8F5E9"));
                else if (result.IsCompareWithSample && !g.MatchesSample)
                    ws.Row(r).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FFEBEE"));
                else if (g.HasNoPropertySet)
                    ws.Row(r).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F5F5F5"));

                r++;
            }

            ws.SheetView.FreezeRows(headerRow);
            ws.Columns(1, headers.Length).AdjustToContents(1, 60);
            foreach (var col in ws.Columns(1, headers.Length))
            {
                if (col.Width > 60) col.Width = 60;
            }
        }

        private static void WriteDetailsSheet(XLWorkbook workbook, PropertyCompareResult result)
        {
            var ws = workbook.Worksheets.Add("ChiTietDoiTuong");

            var propCols = new List<(string PsName, string PropName, string Key, string Header)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var g in result.Groups)
            {
                foreach (var ent in g.Entities)
                {
                    foreach (var v in ent.Values)
                    {
                        string key = PropertyKey.Format(v.PropertySetName, v.PropertyName);
                        if (seen.Add(key))
                        {
                            propCols.Add((v.PropertySetName, v.PropertyName, key, PropertyKey.FormatDisplay(v.PropertySetName, v.PropertyName)));
                        }
                    }
                }
            }
            propCols.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Header, b.Header));

            var baseHeaders = new[] { "STT", "Nhóm", "Trạng thái", "Handle", "Loại ĐT", "Layer", "Số PS gắn" };
            int totalCols = baseHeaders.Length + propCols.Count;

            for (int c = 0; c < baseHeaders.Length; c++)
            {
                StyleHeaderCell(ws.Cell(1, c + 1), baseHeaders[c]);
            }
            for (int c = 0; c < propCols.Count; c++)
            {
                StyleHeaderCell(ws.Cell(1, baseHeaders.Length + c + 1), propCols[c].Header);
            }

            int r = 2;
            int stt = 1;
            foreach (var g in result.Groups)
            {
                string statusText = g.HasNoPropertySet
                    ? "Chưa gắn PS"
                    : (result.IsCompareWithSample ? (g.MatchesSample ? "Giống mẫu" : "Khác mẫu") : "Đã phân nhóm");

                foreach (var ent in g.Entities)
                {
                    ws.Cell(r, 1).Value = stt++;
                    ws.Cell(r, 2).Value = g.GroupLabel;
                    ws.Cell(r, 3).Value = statusText;
                    ws.Cell(r, 4).Value = ent.Handle;
                    ws.Cell(r, 5).Value = ent.EntityType;
                    ws.Cell(r, 6).Value = ent.Layer;
                    ws.Cell(r, 7).Value = ent.TotalAttachedPropertySetCount;

                    var valLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var v in ent.Values)
                    {
                        valLookup[PropertyKey.Format(v.PropertySetName, v.PropertyName)] = v.DisplayValue;
                    }

                    for (int c = 0; c < propCols.Count; c++)
                    {
                        if (valLookup.TryGetValue(propCols[c].Key, out string? val))
                        {
                            ws.Cell(r, baseHeaders.Length + c + 1).Value = val ?? "";
                        }
                    }

                    if (result.IsCompareWithSample)
                    {
                        ws.Cell(r, 3).Style.Fill.SetBackgroundColor(
                            g.MatchesSample ? XLColor.FromHtml("#E8F5E9") : XLColor.FromHtml("#FFEBEE"));
                    }
                    r++;
                }
            }

            ws.SheetView.FreezeRows(1);
            if (totalCols > 0)
            {
                ws.Columns(1, totalCols).AdjustToContents(1, 50);
                foreach (var col in ws.Columns(1, totalCols))
                {
                    if (col.Width > 50) col.Width = 50;
                }
            }
        }

        private static void StyleHeaderCell(IXLCell cell, string text)
        {
            cell.Value = text;
            cell.Style.Font.SetBold(true);
            cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#4472C4"));
            cell.Style.Font.SetFontColor(XLColor.White);
            cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        }
    }
}
