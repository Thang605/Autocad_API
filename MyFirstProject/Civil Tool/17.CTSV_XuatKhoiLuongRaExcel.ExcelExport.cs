using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        private static void ExportMultipleSheetsToExcel(List<SheetData> allSheetData, string filePath, bool useDefaultSorting, int decimalPlaces)
        {
            try
            {
                using var workbook = new XLWorkbook();

                // Dictionary để lưu tổng khối lượng của từng đường/sheet
                // Key: SheetName, Value: Dictionary<MaterialType, TotalVolume>
                var summaryData = new List<SummaryRowData>();

                // Lấy danh sách tất cả các loại vật liệu từ tất cả các sheet
                var allMaterialTypes = new HashSet<string>();

                foreach (var sheetData in allSheetData)
                {
                    A.Ed.WriteMessage($"\n  📄 Tạo sheet: {sheetData.SheetName}");

                    // Xử lý dữ liệu cho sheet này - truyền thêm thông tin alignment, SampleLineGroup và số lượng SLG
                    var pivotData = CreatePivotTableData(sheetData.MaterialInfoList, sheetData.AlignmentName, sheetData.SampleLineGroupName, sheetData.SampleLineGroupCount, sheetData.QTOMaterialOrder, useDefaultSorting);

                    // Tạo worksheet
                    var worksheet = workbook.Worksheets.Add(sheetData.SheetName);

                    // Xuất dữ liệu vào sheet (truyền hasSummarySheet = true nếu có > 1 sheet)
                    bool hasSummarySheet = allSheetData.Count > 1;
                    ExportSheetData(worksheet, pivotData, sheetData.AlignmentName, sheetData.SampleLineGroupName, decimalPlaces, hasSummarySheet);

                    A.Ed.WriteMessage($"\n  ✓ Sheet '{sheetData.SheetName}': {pivotData.StakeInfos.Count} cọc, {pivotData.MaterialTypes.Count} vật liệu");

                    // Thu thập dữ liệu tổng hợp cho sheet TỔNG HỢP
                    // Dòng tổng cộng trong sheet chi tiết = 2 dòng thông tin (Dự án, Địa điểm) + Title row + Header row + số cọc + 1
                    int totalRowInSheet = 4 + pivotData.StakeInfos.Count + 1;
                    int volumeStartColInSheet = 3 + pivotData.MaterialTypes.Count;

                    var rowData = new SummaryRowData
                    {
                        AlignmentName = sheetData.AlignmentName,
                        SampleLineGroupName = sheetData.SampleLineGroupName,
                        SheetName = sheetData.SheetName,
                        TotalRowNumber = totalRowInSheet,
                        MaterialColumnMapping = new Dictionary<string, int>()
                    };

                    // Lưu vị trí cột của từng loại vật liệu (cột khối lượng)
                    for (int i = 0; i < pivotData.MaterialTypes.Count; i++)
                    {
                        string materialType = pivotData.MaterialTypes[i];
                        allMaterialTypes.Add(materialType);
                        // Cột khối lượng = volumeStartCol + i
                        rowData.MaterialColumnMapping[materialType] = volumeStartColInSheet + i;
                    }

                    summaryData.Add(rowData);
                }

                // Tạo sheet TỔNG HỢP và đặt ở đầu
                if (summaryData.Count > 1)
                {
                    A.Ed.WriteMessage($"\n  📄 Tạo sheet: TỔNG HỢP");
                    var summarySheet = workbook.Worksheets.Add("TỔNG HỢP");
                    ExportSummarySheet(summarySheet, summaryData, allMaterialTypes.ToList(), decimalPlaces);

                    // Di chuyển sheet TỔNG HỢP lên đầu
                    summarySheet.Position = 1;

                    A.Ed.WriteMessage($"\n  ✓ Sheet 'TỔNG HỢP': {summaryData.Count} đường");
                }

                // Save workbook
                workbook.SaveAs(filePath);
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi xuất Excel: {ex.Message}");
                throw;
            }
        }

        private static void ExportSummarySheet(IXLWorksheet worksheet, List<SummaryRowData> summaryData, List<string> materialTypes, int decimalPlaces)
        {
            try
            {
                int currentRow = 1;

                // Sắp xếp vật liệu theo thứ tự từ Material List (QTO)
                var orderedMaterials = SortMaterialsByPriority(materialTypes, _currentQTOMaterialOrder);
                int materialCount = orderedMaterials.Count;
                int totalCols = 1 + materialCount + 1; // Tên đường + các cột khối lượng + Ghi chú

                // ===== THÔNG TIN DỰ ÁN =====
                worksheet.Cell(currentRow, 1).Value = "Dự án:";
                worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                currentRow++;

                worksheet.Cell(currentRow, 1).Value = "Địa điểm:";
                worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                currentRow++;

                // ===== TITLE =====
                worksheet.Cell(currentRow, 1).Value = "BẢNG KHỐI LƯỢNG TẤT CẢ CÁC ĐƯỜNG";
                worksheet.Range(currentRow, 1, currentRow, totalCols).Merge();
                var titleCell = worksheet.Cell(currentRow, 1);
                titleCell.Style.Font.Bold = true;
                titleCell.Style.Font.FontSize = 14;
                titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                titleCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                titleCell.Style.Fill.BackgroundColor = XLColor.LightGreen;
                worksheet.Row(currentRow).Height = 30;
                currentRow++;

                // ===== HEADER =====
                worksheet.Cell(currentRow, 1).Value = "Tên đường";

                for (int i = 0; i < materialCount; i++)
                {
                    worksheet.Cell(currentRow, 2 + i).Value = $"{orderedMaterials[i]} (m³)";
                }

                // Cột Ghi chú
                worksheet.Cell(currentRow, totalCols).Value = "Ghi chú";

                // Style cho header
                for (int col = 1; col <= totalCols; col++)
                {
                    var headerCell = worksheet.Cell(currentRow, col);
                    headerCell.Style.Font.Bold = true;
                    headerCell.Style.Font.FontSize = 11;
                    headerCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    headerCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    headerCell.Style.Fill.BackgroundColor = XLColor.LightGray;
                    headerCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                }
                worksheet.Row(currentRow).Height = 20;
                currentRow++;

                // ===== DATA ROWS - Sử dụng công thức tham chiếu đến các sheet khác =====
                int dataStartRow = currentRow;
                foreach (var rowData in summaryData)
                {
                    // Tên đường (Alignment - SampleLineGroup)
                    string displayName = rowData.AlignmentName;
                    worksheet.Cell(currentRow, 1).Value = displayName;

                    // Khối lượng từng loại vật liệu - sử dụng công thức tham chiếu
                    for (int i = 0; i < materialCount; i++)
                    {
                        string materialType = orderedMaterials[i];

                        // Kiểm tra xem sheet có chứa loại vật liệu này không
                        if (rowData.MaterialColumnMapping.ContainsKey(materialType))
                        {
                            int colInSheet = rowData.MaterialColumnMapping[materialType];
                            string columnLetter = GetExcelColumnLetter(colInSheet);

                            // Tạo công thức tham chiếu: ='SheetName'!CellRef
                            // Cần escape tên sheet nếu chứa ký tự đặc biệt
                            string escapedSheetName = rowData.SheetName.Contains(" ") || rowData.SheetName.Contains("-")
                                ? $"'{rowData.SheetName}'"
                                : rowData.SheetName;
                            string formula = $"={escapedSheetName}!{columnLetter}{rowData.TotalRowNumber}";

                            worksheet.Cell(currentRow, 2 + i).FormulaA1 = formula;
                        }
                        else
                        {
                            // Nếu sheet không có loại vật liệu này, đặt giá trị 0
                            worksheet.Cell(currentRow, 2 + i).Value = 0;
                        }
                        worksheet.Cell(currentRow, 2 + i).Style.NumberFormat.Format = "0." + new string('0', decimalPlaces);
                    }

                    // Style cho data rows
                    for (int col = 1; col <= totalCols; col++)
                    {
                        var dataCell = worksheet.Cell(currentRow, col);
                        dataCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        dataCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        dataCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    }
                    // Căn trái cho cột tên đường
                    worksheet.Cell(currentRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                    currentRow++;
                }
                int dataEndRow = currentRow - 1;

                // ===== TOTAL ROW - Sử dụng công thức SUM =====
                worksheet.Cell(currentRow, 1).Value = "TỔNG CỘNG";

                for (int i = 0; i < materialCount; i++)
                {
                    // Sử dụng công thức SUM để tính tổng các ô phía trên
                    string columnLetter = GetExcelColumnLetter(2 + i);
                    string sumFormula = $"=SUM({columnLetter}{dataStartRow}:{columnLetter}{dataEndRow})";
                    worksheet.Cell(currentRow, 2 + i).FormulaA1 = sumFormula;
                    worksheet.Cell(currentRow, 2 + i).Style.NumberFormat.Format = "0." + new string('0', decimalPlaces);
                }

                // Style cho total row
                for (int col = 1; col <= totalCols; col++)
                {
                    var totalCell = worksheet.Cell(currentRow, col);
                    totalCell.Style.Font.Bold = true;
                    totalCell.Style.Font.FontSize = 11;
                    totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    totalCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    totalCell.Style.Fill.BackgroundColor = XLColor.LightYellow;
                    totalCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                }
                worksheet.Row(currentRow).Height = 22;

                // ===== COLUMN WIDTHS =====
                worksheet.Column(1).Width = 20;
                for (int i = 2; i <= totalCols - 1; i++)
                {
                    worksheet.Column(i).Width = 15;
                }
                worksheet.Column(totalCols).Width = 20; // Cột Ghi chú
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi tạo sheet tổng hợp: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Chuyển đổi số cột thành chữ cái cột Excel (1=A, 2=B, ..., 27=AA, ...)
        /// </summary>
        private static string GetExcelColumnLetter(int columnNumber)
        {
            string columnLetter = "";
            while (columnNumber > 0)
            {
                int modulo = (columnNumber - 1) % 26;
                columnLetter = Convert.ToChar('A' + modulo) + columnLetter;
                columnNumber = (columnNumber - modulo) / 26;
            }
            return columnLetter;
        }

        private static void ExportSheetData(IXLWorksheet worksheet, PivotTableData pivotData, string alignmentName, string sampleLineGroupName, int decimalPlaces, bool hasSummarySheet)
        {
            try
            {
                int currentRow = 1;
                string numberFormat = "0." + new string('0', decimalPlaces);
                int materialCount = pivotData.MaterialTypes.Count;

                // ===== THÔNG TIN DỰ ÁN =====
                // Tổng cột = 2 (Tên cọc, Khoảng cách) + số vật liệu (diện tích) + số vật liệu (khối lượng) + 1 (Ghi chú)
                int totalCols = 2 + materialCount + materialCount + 1;

                // Tham chiếu sheet TỔNG HỢP qua công thức nếu có nhiều sheet
                if (hasSummarySheet)
                {
                    worksheet.Cell(currentRow, 1).FormulaA1 = "='TỔNG HỢP'!A1";
                }
                else
                {
                    worksheet.Cell(currentRow, 1).Value = "Dự án:";
                }
                worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                currentRow++;

                if (hasSummarySheet)
                {
                    worksheet.Cell(currentRow, 1).FormulaA1 = "='TỔNG HỢP'!A2";
                }
                else
                {
                    worksheet.Cell(currentRow, 1).Value = "Địa điểm:";
                }
                worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                currentRow++;

                // ===== TITLE =====
                string title = $"BẢNG KHỐI LƯỢNG VẬT LIỆU - {alignmentName}";

                worksheet.Cell(currentRow, 1).Value = title;
                worksheet.Range(currentRow, 1, currentRow, totalCols).Merge();
                var titleCell = worksheet.Cell(currentRow, 1);
                titleCell.Style.Font.Bold = true;
                titleCell.Style.Font.FontSize = 14;
                titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                titleCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                titleCell.Style.Fill.BackgroundColor = XLColor.LightBlue;
                worksheet.Row(currentRow).Height = 30;
                currentRow++;

                // Bỏ dòng Subtitle (SampleLineGroup)

                // ===== HEADER =====
                int headerRow = currentRow;
                worksheet.Cell(currentRow, 1).Value = "Tên cọc";
                worksheet.Cell(currentRow, 2).Value = "Khoảng cách lẻ (m)";

                // Cột diện tích (m²)
                for (int i = 0; i < materialCount; i++)
                {
                    worksheet.Cell(currentRow, 3 + i).Value = $"{pivotData.MaterialTypes[i]} (m²)";
                }

                // Cột khối lượng (m³)
                int volumeStartCol = 3 + materialCount;
                for (int i = 0; i < materialCount; i++)
                {
                    worksheet.Cell(currentRow, volumeStartCol + i).Value = $"{pivotData.MaterialTypes[i]} (m³)";
                }

                // Cột Ghi chú
                worksheet.Cell(currentRow, totalCols).Value = "Ghi chú";

                // Style cho header
                for (int col = 1; col <= totalCols; col++)
                {
                    var headerCell = worksheet.Cell(currentRow, col);
                    headerCell.Style.Font.Bold = true;
                    headerCell.Style.Font.FontSize = 11;
                    headerCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    headerCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    headerCell.Style.Fill.BackgroundColor = XLColor.LightGray;
                    headerCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                }
                worksheet.Row(currentRow).Height = 20;
                currentRow++;

                // ===== DATA ROWS =====
                int dataStartRow = currentRow;

                // Xử lý từng dòng dữ liệu
                for (int rowIdx = 0; rowIdx < pivotData.StakeInfos.Count; rowIdx++)
                {
                    var stakeInfo = pivotData.StakeInfos[rowIdx];

                    worksheet.Cell(currentRow, 1).Value = stakeInfo.StakeName;

                    // Làm tròn khoảng cách đến số chữ số thập phân đã chọn
                    double spacingRounded = Math.Round(stakeInfo.SpacingPrev, decimalPlaces);
                    worksheet.Cell(currentRow, 2).Value = spacingRounded;
                    worksheet.Cell(currentRow, 2).Style.NumberFormat.Format = numberFormat;

                    // Xuất cột diện tích (m²) - giữ giá trị trực tiếp vì đây là dữ liệu gốc
                    // MaterialAdditionalValues chỉ cộng vào dòng ĐẦU TIÊN (rowIdx == 0) để tránh cộng trùng
                    for (int i = 0; i < materialCount; i++)
                    {
                        string materialType = pivotData.MaterialTypes[i];
                        double area = stakeInfo.MaterialAreas.ContainsKey(materialType) ? stakeInfo.MaterialAreas[materialType] : 0.0;

                        if (rowIdx == 0 && pivotData.MaterialAdditionalValues.ContainsKey(materialType))
                        {
                            area += pivotData.MaterialAdditionalValues[materialType];
                        }

                        // Làm tròn đến số chữ số thập phân đã chọn
                        double areaRounded = Math.Round(area, decimalPlaces);

                        // Luôn hiển thị giá trị số (0 thay vì "-")
                        worksheet.Cell(currentRow, 3 + i).Value = areaRounded;
                        worksheet.Cell(currentRow, 3 + i).Style.NumberFormat.Format = numberFormat;
                    }

                    // Xuất cột khối lượng (m³) - SỬ DỤNG CÔNG THỨC EXCEL
                    // Công thức: =(Diện tích trước + Diện tích sau) / 2 * Khoảng cách
                    for (int i = 0; i < materialCount; i++)
                    {
                        int areaCol = 3 + i; // Cột diện tích tương ứng
                        string areaColLetter = GetExcelColumnLetter(areaCol);
                        string spacingColLetter = GetExcelColumnLetter(2); // Cột B - khoảng cách

                        if (rowIdx == 0)
                        {
                            // Dòng đầu tiên: không có diện tích trước, khối lượng = 0
                            // Công thức: =(0 + D3)/2*C3 = 0 (vì C3 = 0 cho dòng đầu)
                            string formula = $"=({areaColLetter}{currentRow}+0)/2*{spacingColLetter}{currentRow}";
                            worksheet.Cell(currentRow, volumeStartCol + i).FormulaA1 = formula;
                        }
                        else
                        {
                            // Các dòng sau: có diện tích trước
                            // Công thức: =(D_prev + D_curr)/2*C_curr
                            int prevRow = currentRow - 1;
                            string formula = $"=({areaColLetter}{prevRow}+{areaColLetter}{currentRow})/2*{spacingColLetter}{currentRow}";
                            worksheet.Cell(currentRow, volumeStartCol + i).FormulaA1 = formula;
                        }
                        worksheet.Cell(currentRow, volumeStartCol + i).Style.NumberFormat.Format = numberFormat;
                    }

                    // Style cho data rows
                    for (int col = 1; col <= totalCols; col++)
                    {
                        var dataCell = worksheet.Cell(currentRow, col);
                        dataCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        dataCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        dataCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    }

                    currentRow++;
                }
                int dataEndRow = currentRow - 1;

                // ===== TOTAL ROW - SỬ DỤNG CÔNG THỨC SUM =====
                worksheet.Cell(currentRow, 1).Value = "TỔNG CỘNG";

                // Tổng khoảng cách - sử dụng công thức SUM
                string spacingCol = GetExcelColumnLetter(2);
                string sumSpacingFormula = $"=SUM({spacingCol}{dataStartRow}:{spacingCol}{dataEndRow})";
                worksheet.Cell(currentRow, 2).FormulaA1 = sumSpacingFormula;
                worksheet.Cell(currentRow, 2).Style.NumberFormat.Format = numberFormat;

                // Tổng cột diện tích (m²) - sử dụng công thức SUM
                for (int i = 0; i < materialCount; i++)
                {
                    string colLetter = GetExcelColumnLetter(3 + i);
                    string sumFormula = $"=SUM({colLetter}{dataStartRow}:{colLetter}{dataEndRow})";
                    worksheet.Cell(currentRow, 3 + i).FormulaA1 = sumFormula;
                    worksheet.Cell(currentRow, 3 + i).Style.NumberFormat.Format = numberFormat;
                }

                // Tổng cột khối lượng (m³) - sử dụng công thức SUM
                for (int i = 0; i < materialCount; i++)
                {
                    string colLetter = GetExcelColumnLetter(volumeStartCol + i);
                    string sumFormula = $"=SUM({colLetter}{dataStartRow}:{colLetter}{dataEndRow})";
                    worksheet.Cell(currentRow, volumeStartCol + i).FormulaA1 = sumFormula;
                    worksheet.Cell(currentRow, volumeStartCol + i).Style.NumberFormat.Format = numberFormat;
                }

                // Style cho total row - Đổi từ Medium sang Thin
                for (int col = 1; col <= totalCols; col++)
                {
                    var totalCell = worksheet.Cell(currentRow, col);
                    totalCell.Style.Font.Bold = true;
                    totalCell.Style.Font.FontSize = 11;
                    totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    totalCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    totalCell.Style.Fill.BackgroundColor = XLColor.LightYellow;
                    totalCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                }
                worksheet.Row(currentRow).Height = 22;

                // ===== COLUMN WIDTHS =====
                worksheet.Column(1).Width = 12;
                worksheet.Column(2).Width = 15;
                for (int i = 3; i <= totalCols - 1; i++)
                {
                    worksheet.Column(i).Width = 15;
                }
                worksheet.Column(totalCols).Width = 20; // Cột Ghi chú

                // ===== BỎ AUTO FILTER =====
                // Đã bỏ dòng: worksheet.Range(2, 1, dataEndRow, totalCols).SetAutoFilter();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi xuất sheet: {ex.Message}");
                throw;
            }
        }
    }
}
