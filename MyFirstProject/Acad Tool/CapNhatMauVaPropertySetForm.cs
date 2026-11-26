// (C) Copyright 2026 by T27
//
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Exception = System.Exception;

namespace Civil3DCsharp
{
    /// <summary>
    /// Form giao diện Cập Nhật Màu Layer & Property Set cho 3D Solid / Surface (Chuẩn BIM / EIR).
    /// Hỗ trợ nhận diện màu theo Tên cấu kiện hoặc Loại vật liệu, Pick CAD, Xuất/Nhập Excel và ghi nhớ thông số.
    /// </summary>
    public partial class CapNhatMauVaPropertySetForm : Form
    {
        #region Persistent State (Ghi nhớ giữa các lần chạy)
        private static Dictionary<string, LayerBimSavedState> _savedLayerStates = new(StringComparer.OrdinalIgnoreCase);
        private static string _lastExcelPath = "";
        private static bool _lastUpdateColor = true;
        private static bool _lastApplyByLayer = true;
        private static bool _lastUpdatePropertySet = true;
        private static bool _lastOnlyMissing = false;
        private static bool _lastOnlyWithEntities = true;
        private static string _lastTenCongTrinh = "";
        private static string _lastViTri = "";
        private static string _lastHangMuc = CapNhatMauVaPropertySetCmd.DefaultCategoryName;
        private static Size _lastFormSize = new Size(1160, 700);
        private static int _lastSelectedTab = 0;
        #endregion

        private List<BimStandardPreset> _presets = new();
        private List<LayerBimRowModel> _allLayerRows = new();
        private bool _isUpdatingGrid = false;
        private bool _isUpdatingPresetGrid = false;
        private bool _suppressHangMucSync = false;
        private string _previousDefaultHangMuc = _lastHangMuc;
        private ComboBox? _activeVatLieuCombo;

        public CapNhatMauVaPropertySetForm()
        {
            InitializeComponent();
            _presets = BimPresetManager.LoadPresets();

            LoadDataFromDrawing();
            PopulatePresetReferenceGrid();
            PopulateLayersGrid();
            RestoreLastSettings();
        }

        #region Layer Grid Events
        private void DgvLayers_EditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (_activeVatLieuCombo != null)
            {
                _activeVatLieuCombo.DropDownClosed -= VatLieuCombo_DropDownClosed;
                _activeVatLieuCombo = null;
            }

            if (dgvLayers.CurrentCell?.OwningColumn?.Name == "colVatLieu" && e.Control is ComboBox cb)
            {
                cb.DropDownStyle = ComboBoxStyle.DropDown;
                cb.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                cb.AutoCompleteSource = AutoCompleteSource.ListItems;
                cb.DropDownClosed += VatLieuCombo_DropDownClosed;
                _activeVatLieuCombo = cb;
            }
        }

        private void VatLieuCombo_DropDownClosed(object? sender, EventArgs e)
        {
            if (dgvLayers.IsCurrentCellInEditMode && dgvLayers.IsCurrentCellDirty)
            {
                dgvLayers.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void DgvLayers_CellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
        {
            if (_isUpdatingGrid || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvLayers.Columns[e.ColumnIndex].Name != "colVatLieu") return;

            string formatted = e.FormattedValue?.ToString()?.Trim() ?? "";
            EnsureVatLieuComboItem(formatted);
            if (_activeVatLieuCombo != null && !_activeVatLieuCombo.Items.Contains(formatted))
            {
                _activeVatLieuCombo.Items.Add(formatted);
            }
        }

        private void DgvLayers_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (_isUpdatingGrid || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var row = dgvLayers.Rows[e.RowIndex];
            if (row.Tag is not LayerBimRowModel model) return;

            string colName = dgvLayers.Columns[e.ColumnIndex].Name;
            if (colName == "colCheck")
            {
                model.IsSelected = Convert.ToBoolean(row.Cells["colCheck"].Value);
                UpdateSummary();
            }
            else if (colName == "colCauKien")
            {
                OnCauKienOrVatLieuCellChanged(row, model, editedCauKien: true);
            }
            else if (colName == "colVatLieu")
            {
                OnCauKienOrVatLieuCellChanged(row, model, editedCauKien: false);
            }
            else if (colName == "colDoChat")
            {
                model.DoChat = row.Cells["colDoChat"].Value?.ToString()?.Trim() ?? "";
            }
            else if (colName == "colBeDay")
            {
                string val = row.Cells["colBeDay"].Value?.ToString()?.Trim().Replace(',', '.') ?? "";
                model.BeDay = (double.TryParse(val, NumberStyles.Any, CultureInfo.InvariantCulture, out double dVal) && dVal >= 0)
                    ? Math.Round(dVal, 3)
                    : 0.0;

                _isUpdatingGrid = true;
                try { row.Cells["colBeDay"].Value = model.BeDayText; }
                finally { _isUpdatingGrid = false; }
            }
        }

        private void OnCauKienOrVatLieuCellChanged(DataGridViewRow row, LayerBimRowModel model, bool editedCauKien)
        {
            bool autoAssignedEarthMaterial = false;
            if (editedCauKien)
            {
                model.CauKien = row.Cells["colCauKien"].Value?.ToString()?.Trim() ?? "";
                if (IsEarthShoulderOrSlopeComponent(model.CauKien))
                {
                    model.VatLieu = "Đất nền";
                    autoAssignedEarthMaterial = true;
                }
            }
            else
            {
                model.VatLieu = row.Cells["colVatLieu"].Value?.ToString()?.Trim() ?? "";
            }

            bool keepCustom = model.SelectedPresetCode == "CUSTOM";
            if (keepCustom)
            {
                string editedText = editedCauKien ? model.CauKien : model.VatLieu;
                if (BimPresetManager.FindPresetByMaterial(editedText, _presets) != null)
                {
                    keepCustom = false;
                }
            }

            if (!keepCustom)
            {
                if (ApplyComponentOrMaterialColor(model))
                {
                    model.IsSelected = true;
                }
                else
                {
                    model.SelectedPresetCode = "";
                    model.NewR = null;
                    model.NewG = null;
                    model.NewB = null;
                }
            }

            _isUpdatingGrid = true;
            try
            {
                row.Cells["colCheck"].Value = model.IsSelected;
                if ((!editedCauKien || autoAssignedEarthMaterial) &&
                    !string.Equals(row.Cells["colVatLieu"].Value?.ToString(), model.VatLieu, StringComparison.Ordinal))
                {
                    EnsureVatLieuComboItem(model.VatLieu);
                    row.Cells["colVatLieu"].Value = model.VatLieu;
                }
                row.Cells["colDoChat"].Value = model.DoChat;
                dgvLayers.InvalidateCell(row.Cells["colNewColorPreview"]);
            }
            finally
            {
                _isUpdatingGrid = false;
            }
            UpdateSummary();
        }

        private void DgvLayers_CellClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvLayers.Columns[e.ColumnIndex].Name != "colNewColorPreview") return;

            var row = dgvLayers.Rows[e.RowIndex];
            if (row.Tag is LayerBimRowModel model)
            {
                PromptCustomColor(model, row);
            }
        }

        private void PromptCustomColor(LayerBimRowModel model, DataGridViewRow row)
        {
            using var cd = new ColorDialog
            {
                Color = model.NewColor ?? model.CurrentColor,
                FullOpen = true
            };
            if (cd.ShowDialog(this) != DialogResult.OK) return;

            model.NewR = cd.Color.R;
            model.NewG = cd.Color.G;
            model.NewB = cd.Color.B;
            model.SelectedPresetCode = "CUSTOM";
            model.IsSelected = true;

            _isUpdatingGrid = true;
            try { row.Cells["colCheck"].Value = true; }
            finally { _isUpdatingGrid = false; }

            dgvLayers.InvalidateCell(row.Cells["colNewColorPreview"]);
            UpdateSummary();
        }
        #endregion

        #region Toolbar Actions: Auto Match, Pick CAD, Check/Uncheck
        private void BtnAutoMatchAll_Click(object? sender, EventArgs e)
        {
            dgvLayers.EndEdit();
            int matchedCount = 0;

            foreach (var model in _allLayerRows)
            {
                if (ApplyComponentOrMaterialColor(model))
                {
                    model.IsSelected = true;
                    matchedCount++;
                }
            }

            FilterLayersGrid();
            MessageBox.Show(
                $"Đã nhận diện màu theo Tên cấu kiện / Loại vật liệu cho {matchedCount}/{_allLayerRows.Count} Layer!",
                "Nhận diện màu",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void BtnPickObject_Click(object? sender, EventArgs e)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            string selectedLayerName = "";
            using (var interaction = ed.StartUserInteraction(this))
            {
                var pOpt = new PromptEntityOptions("\nChọn đối tượng (3D Solid, Body, Surface,...) trên bản vẽ: ");
                pOpt.SetRejectMessage("\nChỉ chọn đối tượng AutoCAD hợp lệ!");
                pOpt.AddAllowedClass(typeof(Entity), true);

                var pRes = ed.GetEntity(pOpt);
                interaction.End();

                if (pRes.Status == PromptStatus.OK)
                {
                    using var tr = doc.Database.TransactionManager.StartTransaction();
                    if (tr.GetObject(pRes.ObjectId, OpenMode.ForRead) is Entity ent)
                    {
                        selectedLayerName = ent.Layer;
                        ReadPickedEntityPropertySet(tr, ent);
                    }
                    tr.Commit();
                }
            }

            if (!string.IsNullOrEmpty(selectedLayerName))
            {
                var rowMatch = _allLayerRows.FirstOrDefault(x => string.Equals(x.LayerName, selectedLayerName, StringComparison.OrdinalIgnoreCase));
                if (rowMatch != null && rowMatch.TotalEntityCount == 0 && chkOnlyWithEntities.Checked)
                {
                    chkOnlyWithEntities.Checked = false;
                }
                txtSearch.Text = selectedLayerName;
            }
        }

        private void ReadPickedEntityPropertySet(Transaction tr, Entity ent)
        {
            try
            {
                var propSetIds = PropertyDataServices.GetPropertySets(ent);
                if (propSetIds == null) return;

                foreach (ObjectId psId in propSetIds)
                {
                    if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;
                    if (tr.GetObject(ps.PropertySetDefinition, OpenMode.ForRead) is not PropertySetDefinition def) continue;

                    foreach (PropertyDefinition pDef in def.Definitions)
                    {
                        int pId = ps.PropertyNameToId(pDef.Name);
                        if (pId < 0) continue;
                        string strVal = ps.GetAt(pId)?.ToString()?.Trim() ?? "";
                        if (string.IsNullOrEmpty(strVal)) continue;

                        string norm = CapNhatMauVaPropertySetCmd.NormalizePropertyName(pDef.Name);
                        if ((norm == "tencongtrinh" || norm == "tenduan") && string.IsNullOrEmpty(txtTenCongTrinh.Text.Trim()))
                            txtTenCongTrinh.Text = strVal;
                        else if ((norm == "vitri" || norm == "diadiem") && string.IsNullOrEmpty(txtViTri.Text.Trim()))
                            txtViTri.Text = strVal;
                        else if (norm == "hangmuc" && string.IsNullOrEmpty(txtHangMuc.Text.Trim()))
                            txtHangMuc.Text = strVal;
                    }
                }
            }
            catch { }
        }

        private void SetVisibleLayersChecked(bool isChecked)
        {
            dgvLayers.EndEdit();
            _isUpdatingGrid = true;
            try
            {
                if (!isChecked)
                {
                    foreach (var m in _allLayerRows) m.IsSelected = false;
                }

                foreach (DataGridViewRow row in dgvLayers.Rows)
                {
                    if (row.Tag is LayerBimRowModel m)
                    {
                        m.IsSelected = isChecked;
                        row.Cells["colCheck"].Value = isChecked;
                    }
                }
            }
            finally
            {
                _isUpdatingGrid = false;
            }
            UpdateSummary();
        }
        #endregion

        #region Execute & Persistent Settings
        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            dgvLayers.EndEdit();
            dgvPresets.EndEdit();

            var selectedRows = _allLayerRows.Where(x => x.IsSelected).ToList();
            if (selectedRows.Count == 0)
            {
                MessageBox.Show("Bạn chưa tích chọn Layer nào trong danh sách để cập nhật!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                btnExecute.Enabled = false;
                Cursor.Current = Cursors.WaitCursor;
                SaveCurrentSettings();

                string hangMucDefault = string.IsNullOrWhiteSpace(txtHangMuc.Text)
                    ? CapNhatMauVaPropertySetCmd.DefaultCategoryName
                    : txtHangMuc.Text.Trim();

                var result = CapNhatMauVaPropertySetCmd.ExecuteUpdateAll(
                    selectedRows,
                    chkUpdateColor.Checked,
                    updateDescription: true,
                    chkApplyByLayer.Checked,
                    unlockLayers: true,
                    chkUpdatePropertySet.Checked,
                    chkOnlyMissing.Checked,
                    txtTenCongTrinh.Text.Trim(),
                    txtViTri.Text.Trim(),
                    CapNhatMauVaPropertySetCmd.FixedComponentGroup,
                    hangMucDefault,
                    WriteCommandLineLog,
                    this);

                LoadDataFromDrawing();
                PopulateLayersGrid();

                string psetMsg = "";
                if (chkUpdatePropertySet.Checked)
                {
                    var parts = new List<string>();
                    if (result.updatedSolids > 0) parts.Add($"{result.updatedSolids} 3D Solid");
                    if (result.updatedSurfaces > 0) parts.Add($"{result.updatedSurfaces} Surface");
                    if (parts.Count > 0) psetMsg = $", Property Set cho {string.Join(" & ", parts)}";
                }
                string byLayMsg = chkApplyByLayer.Checked ? $", {result.byLayerCount} đối tượng ByLayer" : "";
                MessageBox.Show($"Đã cập nhật thành công {result.updatedLayers} Layer{psetMsg}{byLayMsg}!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                WriteCommandLineLog($"Lỗi: {ex.Message}");
                MessageBox.Show($"Đã xảy ra lỗi: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnExecute.Enabled = true;
                Cursor.Current = Cursors.Default;
            }
        }

        private static void WriteCommandLineLog(string message)
        {
            try
            {
                Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n{message}");
            }
            catch { }
        }

        private void TxtHangMuc_TextChanged(object? sender, EventArgs e)
        {
            if (_suppressHangMucSync) return;
            string newDefault = txtHangMuc.Text.Trim();
            foreach (var r in _allLayerRows)
            {
                if (string.IsNullOrWhiteSpace(r.HangMuc) ||
                    string.Equals(r.HangMuc, _previousDefaultHangMuc, StringComparison.OrdinalIgnoreCase))
                {
                    r.HangMuc = string.IsNullOrEmpty(newDefault) ? CapNhatMauVaPropertySetCmd.DefaultCategoryName : newDefault;
                }
            }
            _previousDefaultHangMuc = newDefault;
        }

        private void CapNhatMauVaPropertySetForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            try
            {
                dgvLayers.EndEdit();
                dgvPresets.EndEdit();
                SyncGridToPresetsList();
                BimPresetManager.SavePresets(_presets);
            }
            catch { }
            SaveCurrentSettings();
        }

        private void SaveCurrentSettings()
        {
            _savedLayerStates.Clear();
            foreach (var r in _allLayerRows)
            {
                if (!string.IsNullOrEmpty(r.SelectedPresetCode) || !string.IsNullOrEmpty(r.CauKien) ||
                    !string.IsNullOrEmpty(r.VatLieu) || r.IsSelected || !string.IsNullOrEmpty(r.DoChat) ||
                    (r.BeDay.HasValue && r.BeDay.Value > 0) || !string.IsNullOrEmpty(r.HangMuc))
                {
                    _savedLayerStates[r.LayerName] = new LayerBimSavedState
                    {
                        PresetCode = r.SelectedPresetCode,
                        CauKien = r.CauKien,
                        VatLieu = r.VatLieu,
                        DoChat = r.DoChat,
                        BeDay = r.BeDay,
                        HangMuc = r.HangMuc,
                        R = r.NewR,
                        G = r.NewG,
                        B = r.NewB,
                        IsSelected = r.IsSelected
                    };
                }
            }

            _lastUpdateColor = chkUpdateColor.Checked;
            _lastApplyByLayer = chkApplyByLayer.Checked;
            _lastUpdatePropertySet = chkUpdatePropertySet.Checked;
            _lastOnlyMissing = chkOnlyMissing.Checked;
            _lastOnlyWithEntities = chkOnlyWithEntities.Checked;
            _lastTenCongTrinh = txtTenCongTrinh.Text;
            _lastViTri = txtViTri.Text;
            _lastHangMuc = string.IsNullOrWhiteSpace(txtHangMuc.Text)
                ? CapNhatMauVaPropertySetCmd.DefaultCategoryName
                : txtHangMuc.Text.Trim();
            _lastSelectedTab = tabControlMain.SelectedIndex;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        private void RestoreLastSettings()
        {
            _suppressHangMucSync = true;
            try
            {
                chkUpdateColor.Checked = _lastUpdateColor;
                chkApplyByLayer.Checked = _lastApplyByLayer;
                chkUpdatePropertySet.Checked = _lastUpdatePropertySet;
                chkOnlyMissing.Checked = _lastOnlyMissing;
                chkOnlyWithEntities.Checked = _lastOnlyWithEntities;
                txtTenCongTrinh.Text = _lastTenCongTrinh;
                txtViTri.Text = _lastViTri;
                txtNhomCauKien.Text = CapNhatMauVaPropertySetCmd.FixedComponentGroup;
                txtHangMuc.Text = string.IsNullOrWhiteSpace(_lastHangMuc)
                    ? CapNhatMauVaPropertySetCmd.DefaultCategoryName
                    : _lastHangMuc;
                _previousDefaultHangMuc = txtHangMuc.Text.Trim();

                if (_lastSelectedTab >= 0 && _lastSelectedTab < tabControlMain.TabCount)
                    tabControlMain.SelectedIndex = _lastSelectedTab;
            }
            finally
            {
                _suppressHangMucSync = false;
            }
        }
        #endregion
    }
}
