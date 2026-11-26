// (C) Copyright 2026 by T27
//
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ClosedXML.Excel;

namespace Civil3DCsharp
{
    public partial class CapNhatMauVaPropertySetForm
    {
        #region Tab 2: Quản lý Bảng Mẫu Màu Vật Liệu
        private void PopulatePresetReferenceGrid()
        {
            _isUpdatingPresetGrid = true;
            try
            {
                dgvPresets.Rows.Clear();
                foreach (var p in _presets)
                {
                    int rIdx = dgvPresets.Rows.Add();
                    var row = dgvPresets.Rows[rIdx];
                    row.Tag = p;
                    row.Cells["colPCode"].Value = p.Code;
                    row.Cells["colPGroup"].Value = p.GroupName;
                    row.Cells["colPMaterial"].Value = p.MaterialName;
                    row.Cells["colPColor"].Value = "";
                    row.Cells["colPRgb"].Value = p.RgbText;
                    row.Cells["colPHex"].Value = p.HexCode;
                    row.Cells["colPKeywords"].Value = string.Join(", ", p.Keywords);
                }
                UpdatePresetStats();
            }
            finally
            {
                _isUpdatingPresetGrid = false;
            }
        }

        private void UpdatePresetStats()
        {
            if (lblPresetStats != null && !lblPresetStats.IsDisposed)
            {
                lblPresetStats.Text = $"{_presets.Count} mẫu";
            }
        }

        private void SyncGridToPresetsList()
        {
            var list = new List<BimStandardPreset>();
            foreach (DataGridViewRow row in dgvPresets.Rows)
            {
                if (row.Tag is not BimStandardPreset p) continue;

                p.Code = row.Cells["colPCode"].Value?.ToString()?.Trim() ?? p.Code;
                p.GroupName = row.Cells["colPGroup"].Value?.ToString()?.Trim() ?? p.GroupName;
                p.MaterialName = row.Cells["colPMaterial"].Value?.ToString()?.Trim() ?? p.MaterialName;
                string kwStr = row.Cells["colPKeywords"].Value?.ToString() ?? "";
                p.Keywords = kwStr.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                                  .Select(k => k.Trim())
                                  .Where(k => !string.IsNullOrEmpty(k))
                                  .ToArray();
                list.Add(p);
            }
            _presets = list;
        }

        private void SyncPresetsToMainTab()
        {
            foreach (var model in _allLayerRows)
            {
                if (model.SelectedPresetCode != "CUSTOM")
                {
                    ApplyComponentOrMaterialColor(model);
                }
            }
            FilterLayersGrid();
            UpdatePresetStats();
        }

        private void DgvPresets_CellClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvPresets.Columns[e.ColumnIndex].Name == "colPColor")
            {
                PromptPresetColor(e.RowIndex);
            }
        }

        private void DgvPresets_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string colName = dgvPresets.Columns[e.ColumnIndex].Name;
            if (colName == "colPColor" || colName == "colPRgb" || colName == "colPHex")
            {
                PromptPresetColor(e.RowIndex);
            }
        }

        private void PromptPresetColor(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= dgvPresets.Rows.Count) return;
            var row = dgvPresets.Rows[rowIndex];
            if (row.Tag is not BimStandardPreset preset) return;

            using var cd = new ColorDialog { Color = preset.DrawingColor, FullOpen = true };
            if (cd.ShowDialog(this) != DialogResult.OK) return;

            preset.R = cd.Color.R;
            preset.G = cd.Color.G;
            preset.B = cd.Color.B;

            _isUpdatingPresetGrid = true;
            try
            {
                row.Cells["colPRgb"].Value = preset.RgbText;
                row.Cells["colPHex"].Value = preset.HexCode;
            }
            finally
            {
                _isUpdatingPresetGrid = false;
            }
            dgvPresets.InvalidateCell(row.Cells["colPColor"]);
        }

        private void DgvPresets_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (_isUpdatingPresetGrid || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var row = dgvPresets.Rows[e.RowIndex];
            if (row.Tag is not BimStandardPreset preset) return;

            if (dgvPresets.Columns[e.ColumnIndex].Name != "colPHex") return;
            string hexStr = row.Cells["colPHex"].Value?.ToString()?.Trim().TrimStart('#') ?? "";
            if (hexStr.Length != 6) return;

            try
            {
                preset.R = Convert.ToByte(hexStr.Substring(0, 2), 16);
                preset.G = Convert.ToByte(hexStr.Substring(2, 2), 16);
                preset.B = Convert.ToByte(hexStr.Substring(4, 2), 16);

                _isUpdatingPresetGrid = true;
                try { row.Cells["colPRgb"].Value = preset.RgbText; }
                finally { _isUpdatingPresetGrid = false; }
                dgvPresets.InvalidateCell(row.Cells["colPColor"]);
            }
            catch { }
        }

        private void BtnAddPreset_Click(object? sender, EventArgs e)
        {
            var newPreset = new BimStandardPreset
            {
                Code = $"1.{_presets.Count + 1}",
                GroupName = CapNhatMauVaPropertySetCmd.DefaultCategoryName,
                MaterialName = "Vật liệu mới",
                R = 128,
                G = 128,
                B = 128,
                Keywords = new[] { "Vật liệu mới" }
            };

            _presets.Add(newPreset);
            PopulatePresetReferenceGrid();
            int lastIdx = dgvPresets.Rows.Count - 1;
            if (lastIdx >= 0)
            {
                dgvPresets.ClearSelection();
                dgvPresets.Rows[lastIdx].Selected = true;
                dgvPresets.FirstDisplayedScrollingRowIndex = lastIdx;
            }
        }

        private void BtnDeletePreset_Click(object? sender, EventArgs e)
        {
            if (dgvPresets.SelectedRows.Count == 0)
            {
                MessageBox.Show("Vui lòng chọn 1 dòng mẫu màu để xóa!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var row = dgvPresets.SelectedRows[0];
            if (row.Tag is not BimStandardPreset preset) return;

            var dr = MessageBox.Show($"Xóa mẫu [{preset.Code}] {preset.MaterialName}?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (dr == DialogResult.Yes)
            {
                _presets.Remove(preset);
                dgvPresets.Rows.Remove(row);
                UpdatePresetStats();
            }
        }

        private void BtnSavePresets_Click(object? sender, EventArgs e)
        {
            try
            {
                dgvPresets.EndEdit();
                SyncGridToPresetsList();
                BimPresetManager.SavePresets(_presets);
                SyncPresetsToMainTab();
                MessageBox.Show($"Đã lưu {_presets.Count} mẫu màu và đồng bộ sang Tab 1.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi lưu bảng mẫu màu: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnResetPresets_Click(object? sender, EventArgs e)
        {
            var dr = MessageBox.Show($"Khôi phục bảng mẫu màu về {CapNhatMauLayerForm.GetDefaultPresets().Count} mẫu chuẩn mặc định?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (dr != DialogResult.Yes) return;

            _presets = BimPresetManager.ResetToDefaultPresets();
            PopulatePresetReferenceGrid();
            SyncPresetsToMainTab();
            MessageBox.Show("Đã khôi phục bảng mẫu màu mặc định!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void BtnImportPresetExcel_Click(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                Title = "Chọn file Excel Bảng Mẫu Màu Vật Liệu",
                InitialDirectory = !string.IsNullOrEmpty(_lastExcelPath) ? Path.GetDirectoryName(_lastExcelPath) : ""
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var imported = BimPresetManager.ImportPresetsFromExcel(ofd.FileName);
                if (imported.Count > 0)
                {
                    _presets = imported;
                    BimPresetManager.SavePresets(_presets);
                    PopulatePresetReferenceGrid();
                    SyncPresetsToMainTab();
                    MessageBox.Show($"Đã nạp {_presets.Count} mẫu màu từ file Excel!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi nhập bảng mẫu từ Excel: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnExportPresetExcel_Click(object? sender, EventArgs e)
        {
            if (_presets.Count == 0)
            {
                MessageBox.Show("Không có mẫu màu để xuất!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var sfd = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                Title = "Xuất Bảng Mẫu Màu Vật Liệu ra Excel",
                FileName = $"BIM_Color_Presets_{DateTime.Now:yyyyMMdd_HHmm}.xlsx",
                InitialDirectory = !string.IsNullOrEmpty(_lastExcelPath) ? Path.GetDirectoryName(_lastExcelPath) : ""
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                dgvPresets.EndEdit();
                SyncGridToPresetsList();
                BimPresetManager.ExportPresetsToExcel(sfd.FileName, _presets);
                OpenExcelPrompt(sfd.FileName, "Xuất bảng mẫu màu thành công");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi xuất bảng mẫu ra Excel: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        #endregion

        #region Tab 1: Nhập / Xuất Excel Cấu Hình Layer
        private void BtnExportExcel_Click(object? sender, EventArgs e)
        {
            dgvLayers.EndEdit();
            if (_allLayerRows.Count == 0)
            {
                MessageBox.Show("Không có dữ liệu Layer để xuất ra Excel!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var sfd = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                Title = "Xuất cấu hình Màu Layer và BIM ra Excel",
                FileName = $"BIM_Layer_Config_{DateTime.Now:yyyyMMdd_HHmm}.xlsx",
                InitialDirectory = !string.IsNullOrEmpty(_lastExcelPath) ? Path.GetDirectoryName(_lastExcelPath) : ""
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                _lastExcelPath = sfd.FileName;
                using var workbook = new XLWorkbook();
                var ws = workbook.Worksheets.Add("BIM_Layer_Config");

                string[] headers =
                {
                    "STT", "Tên Layer", "Solid / Surface", "Cấu kiện", "Vật liệu",
                    "Độ chặt", "Bề dày (m)", "Hạng mục", "Mã RGB", "Mã HEX", "Mã Mẫu BIM"
                };

                for (int c = 0; c < headers.Length; c++)
                {
                    var cell = ws.Cell(1, c + 1);
                    cell.Value = headers[c];
                    cell.Style.Font.Bold = true;
                    cell.Style.Font.FontColor = XLColor.White;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B365D");
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
                ws.Row(1).Height = 26;

                int row = 2;
                int stt = 1;
                foreach (var item in _allLayerRows)
                {
                    ws.Cell(row, 1).SetValue(stt++);
                    ws.Cell(row, 2).SetValue(item.LayerName);
                    ws.Cell(row, 3).SetValue(FormatEntityCount(item));
                    ws.Cell(row, 4).SetValue(item.CauKien ?? "");
                    ws.Cell(row, 5).SetValue(item.VatLieu ?? "");
                    ws.Cell(row, 6).SetValue(item.DoChat ?? "");
                    ws.Cell(row, 7).SetValue(item.BeDay.HasValue ? item.BeDay.Value.ToString("0.###", CultureInfo.InvariantCulture) : "");
                    ws.Cell(row, 8).SetValue(item.HangMuc ?? "");
                    ws.Cell(row, 9).SetValue(item.NewColor.HasValue ? $"{item.NewR},{item.NewG},{item.NewB}" : "");
                    ws.Cell(row, 10).SetValue(item.NewHexText);
                    ws.Cell(row, 11).SetValue(item.SelectedPresetCode ?? "");

                    if (item.NewColor.HasValue)
                    {
                        try
                        {
                            ws.Cell(row, 10).Style.Fill.BackgroundColor = XLColor.FromArgb(item.NewR!.Value, item.NewG!.Value, item.NewB!.Value);
                            double lum = 0.299 * item.NewR.Value + 0.587 * item.NewG.Value + 0.114 * item.NewB.Value;
                            ws.Cell(row, 10).Style.Font.FontColor = lum < 140 ? XLColor.White : XLColor.Black;
                            ws.Cell(row, 10).Style.Font.Bold = true;
                        }
                        catch { }
                    }
                    row++;
                }

                var range = ws.Range(1, 1, Math.Max(1, row - 1), headers.Length);
                range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                ws.Columns().AdjustToContents(10, 45);
                workbook.SaveAs(sfd.FileName);

                OpenExcelPrompt(sfd.FileName, "Xuất cấu hình Layer thành công");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi xuất file Excel: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnImportExcel_Click(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                Title = "Chọn file Excel cấu hình Màu Layer và BIM",
                InitialDirectory = !string.IsNullOrEmpty(_lastExcelPath) ? Path.GetDirectoryName(_lastExcelPath) : ""
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                _lastExcelPath = ofd.FileName;
                using var workbook = new XLWorkbook(ofd.FileName);
                var ws = workbook.Worksheets.FirstOrDefault() ?? throw new Exception("File Excel không chứa Sheet nào!");
                var rangeUsed = ws.RangeUsed() ?? throw new Exception("File Excel không có dữ liệu!");

                int firstRow = rangeUsed.FirstRow().RowNumber();
                int lastRow = rangeUsed.LastRow().RowNumber();
                int firstCol = rangeUsed.FirstColumn().ColumnNumber();
                int lastCol = rangeUsed.LastColumn().ColumnNumber();

                int headerRow = firstRow;
                int colLayer = -1, colCauKien = -1, colVatLieu = -1, colDoChat = -1, colBeDay = -1, colHangMuc = -1, colRgb = -1, colPreset = -1;

                int maxScan = Math.Min(firstRow + 4, lastRow);
                for (int r = firstRow; r <= maxScan; r++)
                {
                    for (int c = firstCol; c <= lastCol; c++)
                    {
                        string normH = BimPresetManager.NormalizeCompact(ws.Cell(r, c).GetString());
                        if (string.IsNullOrEmpty(normH)) continue;

                        if (normH.Contains("LAYER")) colLayer = c;
                        else if (normH.Contains("CAUKIEN") || normH.Contains("COMPONENT")) colCauKien = c;
                        else if (normH.Contains("VATLIEU") || normH.Contains("MATERIAL")) colVatLieu = c;
                        else if (normH.Contains("DOCHAT")) colDoChat = c;
                        else if (normH.Contains("BEDAY") || normH.Contains("CHIEUDAY") || normH.Contains("THICKNESS")) colBeDay = c;
                        else if (normH.Contains("HANGMUC") || normH.Contains("CATEGORY")) colHangMuc = c;
                        else if (normH.Contains("RGB") || (normH.Contains("MAU") && !normH.Contains("MAUBIM") && !normH.Contains("MAMAU") && !normH.Contains("PRESET"))) colRgb = c;
                        else if (normH.Contains("PRESET") || normH.Contains("MAUBIM") || normH.Contains("MAMAU")) colPreset = c;
                    }

                    if (colLayer > 0 && (colCauKien > 0 || colVatLieu > 0))
                    {
                        headerRow = r;
                        break;
                    }
                }

                if (colLayer <= 0)
                {
                    colLayer = Math.Min(firstCol + 1, lastCol);
                    colCauKien = Math.Min(firstCol + 3, lastCol);
                    colVatLieu = Math.Min(firstCol + 4, lastCol);
                    colDoChat = Math.Min(firstCol + 5, lastCol);
                    colBeDay = Math.Min(firstCol + 6, lastCol);
                    colHangMuc = Math.Min(firstCol + 7, lastCol);
                    colRgb = Math.Min(firstCol + 8, lastCol);
                    colPreset = Math.Min(firstCol + 10, lastCol);
                }

                int importedCount = 0;
                var layerMap = _allLayerRows.ToDictionary(x => x.LayerName.Trim(), x => x, StringComparer.OrdinalIgnoreCase);

                for (int r = headerRow + 1; r <= lastRow; r++)
                {
                    string layerName = ws.Cell(r, colLayer).GetString().Trim();
                    if (string.IsNullOrEmpty(layerName) || !layerMap.TryGetValue(layerName, out var targetModel)) continue;

                    string cauKien = colCauKien > 0 ? ws.Cell(r, colCauKien).GetString().Trim() : "";
                    string vatLieu = colVatLieu > 0 ? ws.Cell(r, colVatLieu).GetString().Trim() : "";
                    string doChat = colDoChat > 0 ? ws.Cell(r, colDoChat).GetString().Trim() : "";
                    string beDayStr = colBeDay > 0 ? ws.Cell(r, colBeDay).GetString().Trim() : "";
                    string hangMuc = colHangMuc > 0 ? ws.Cell(r, colHangMuc).GetString().Trim() : "";
                    string rgbStr = colRgb > 0 ? ws.Cell(r, colRgb).GetString().Trim() : "";
                    string presetCode = colPreset > 0 ? ws.Cell(r, colPreset).GetString().Trim() : "";

                    if (!string.IsNullOrEmpty(cauKien)) targetModel.CauKien = cauKien;
                    if (!string.IsNullOrEmpty(vatLieu)) targetModel.VatLieu = vatLieu;
                    if (!string.IsNullOrEmpty(doChat)) targetModel.DoChat = doChat;
                    if (!string.IsNullOrEmpty(hangMuc)) targetModel.HangMuc = hangMuc;
                    if (!string.IsNullOrEmpty(beDayStr) &&
                        double.TryParse(beDayStr.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double bdv) && bdv >= 0)
                    {
                        targetModel.BeDay = Math.Round(bdv, 3);
                    }

                    bool parsedColor = false;
                    if (!string.IsNullOrEmpty(rgbStr))
                    {
                        var parts = rgbStr.Replace("(", "").Replace(")", "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 3 && byte.TryParse(parts[0], out byte rVal) && byte.TryParse(parts[1], out byte gVal) && byte.TryParse(parts[2], out byte bVal))
                        {
                            targetModel.NewR = rVal;
                            targetModel.NewG = gVal;
                            targetModel.NewB = bVal;
                            targetModel.SelectedPresetCode = !string.IsNullOrEmpty(presetCode) ? presetCode : "CUSTOM";
                            parsedColor = true;
                        }
                    }

                    if (!parsedColor && !ApplyComponentOrMaterialColor(targetModel) && !string.IsNullOrEmpty(presetCode))
                    {
                        var byCode = _presets.FirstOrDefault(x => string.Equals(x.Code, presetCode, StringComparison.OrdinalIgnoreCase));
                        if (byCode != null)
                        {
                            targetModel.SelectedPresetCode = byCode.Code;
                            targetModel.NewR = byCode.R;
                            targetModel.NewG = byCode.G;
                            targetModel.NewB = byCode.B;
                        }
                    }

                    targetModel.IsSelected = true;
                    importedCount++;
                }

                FilterLayersGrid();
                MessageBox.Show($"Đã nạp cấu hình cho {importedCount} Layer từ file Excel!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi nhập dữ liệu từ Excel: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void OpenExcelPrompt(string filePath, string titleMsg)
        {
            var dr = MessageBox.Show($"{titleMsg}:\n{filePath}\n\nBạn có muốn mở file ngay không?", "Thành công", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (dr == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo { FileName = filePath, UseShellExecute = true });
            }
        }
        #endregion
    }
}
